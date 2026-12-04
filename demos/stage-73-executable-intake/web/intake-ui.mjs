import { openExecutable } from "/loader/intake.mjs";

const status = document.querySelector("#status");
const drop = document.querySelector("#drop");
const staged = new Map();
let revision = 0;
const run = document.querySelector("#run");
run.hidden = !new URLSearchParams(location.search).has("run");
document.querySelector("#framework-option").hidden = run.hidden;
const framework = document.querySelector("#framework");
let selection, active;
framework.addEventListener("change", () => {
    const wasRunning = Boolean(active);
    active?.();
    run.disabled = !selection;
    if (wasRunning) {
        revision++;
        status.dataset.state = "ready";
        status.textContent = "Framework files changed. Ready to compile.";
    }
});
run.addEventListener("click", async () => {
    if (!selection) return;
    const current = revision;
    // The app's top-level windows appear in #screen (decision 0128); a new run starts empty.
    const screen = document.querySelector("#screen");
    screen.replaceChildren();
    const view = (await import("/launch/presenter-page.mjs")).createPresenterView(screen);
    const worker = new Worker("/launch/launch-worker.mjs", { type: "module" });
    run.disabled = true;
    status.dataset.state = "running";
    status.textContent = "Compiling and running locally…";
    function finish(state, message) {
        if (current !== revision || active !== cancel) return;
        cancel();
        status.dataset.state = state;
        status.textContent = message;
        run.disabled = false;
    }
    const frameworkFiles = [...framework.files];
    // A trapping build (decision 0180) compiles everything it reaches; give it up to an hour.
    const timeout = new URLSearchParams(location.search).has("traps") ? 3600 : frameworkFiles.length ? 600 : 15;
    const deadline = setTimeout(() => finish("error", `The local entry did not finish within ${timeout} seconds.`), timeout * 1000);
    const cancel = () => {
        clearTimeout(deadline);
        worker.terminate();
        active = undefined;
    };
    active = cancel;
    worker.onmessage = ({ data }) => {
        if (current !== revision || active !== cancel) return;
        if (view.handle(data)) return;
        if (data.winEvent) {
            drop.dispatchEvent(new CustomEvent("standardwasm-winevent", { bubbles: true, detail: data.winEvent }));
            return;
        }
        if (data.progress) { console.log("StandardWasm launch: " + data.progress); return; }
        if (data.error) finish("error", data.error);
        else if (data.result) finish(data.result.state, JSON.stringify(data.result, null, 2));
        // Any other message is not this launch's outcome: name it instead of failing the handler.
        else console.warn("StandardWasm: unhandled launch worker message", JSON.stringify(Object.keys(data ?? {})));
    };
    worker.onerror = () => finish("error", "The local launch worker failed.");
    try {
        const framework = await Promise.all(frameworkFiles.map(async file => ({
            path: file.name, bytes: new Uint8Array(await file.arrayBuffer())
        })));
        const { browserDisplayCapabilities } = await import("/launch/display-context.mjs");
        // Decision 0180: ?traps builds with located run-time traps instead of failing on a -2.
        const traps = new URLSearchParams(location.search).has("traps");
        // ?prebuilt: run the module compiled natively ahead of time (served at /prebuilt/) instead of
        // compiling in the page, as npm run winforms:traps does for the WinForms app.
        const prebuilt = new URLSearchParams(location.search).has("prebuilt");
        // ?idle (#232): end the run at the message loop's first idle with a window shown (state "ran").
        const stopAtIdle = new URLSearchParams(location.search).has("idle");
        if (current === revision && active === cancel)
            worker.postMessage({ ...selection, framework, displayCapabilities: browserDisplayCapabilities(), traps, prebuilt, stopAtIdle });
    } catch (error) {
        finish("error", error.message);
    }
});
drop.style.cssText = "border: 2px dashed; padding: 2rem; max-width: 28rem";
drop.addEventListener("dragover", event => event.preventDefault());
drop.addEventListener("drop", event => {
    event.preventDefault();
    inspect([...event.dataTransfer.files]);
});
for (const name of ["files", "folder"])
    document.querySelector("#" + name).addEventListener("change", event => inspect([...event.target.files]));

async function inspect(sources) {
    const current = ++revision;
    active?.();
    selection = undefined;
    run.disabled = true;
    // Dropping a new executable starts a fresh launch. A follow-up drop of
    // companion files completes the current launch without reselecting it.
    if (sources.some(file => /\.exe$/i.test(file.name) || file.webkitRelativePath)) staged.clear();
    for (const file of sources) {
        const path = file.webkitRelativePath ? file.webkitRelativePath.split("/").slice(1).join("/") : file.name;
        staged.set(path, file);
    }
    status.dataset.state = "loading";
    status.textContent = "Reading local files…";
    try {
        const files = await Promise.all([...staged].map(async ([path, file]) => ({
            path, bytes: new Uint8Array(await file.arrayBuffer())
        })));
        const executables = files.filter(file => /\.exe$/i.test(file.path));
        const candidates = executables.length ? executables : files.filter(file => /\.dll$/i.test(file.path));
        if (candidates.length !== 1) throw Error("Provide one executable and its original companions.");
        const result = openExecutable(files, candidates[0].path);
        const digest = async file => file ? Array.from(
            new Uint8Array(await crypto.subtle.digest("SHA-256", file.bytes)),
            byte => byte.toString(16).padStart(2, "0")).join("") : null;
        const summary = JSON.stringify({
            packageType: result.packageType,
            entry: result.entry.path,
            entryToken: result.entryToken,
            sha256: await digest(result.entry),
            depsSha256: await digest(result.deps),
            configSha256: await digest(result.config)
        }, null, 2);
        if (current !== revision) return;
        selection = result;
        run.disabled = false;
        status.textContent = summary;
        status.dataset.state = "ready";
    } catch (error) {
        if (current !== revision) return;
        status.textContent = error.message;
        status.dataset.state = "error";
    }
}
