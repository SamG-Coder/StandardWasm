// Stage 400 Edge replay driver. Drops an unchanged fixture publish into the
// Stage 74 launcher page, replays the fixture's input script with CDP input
// (Playwright's Chromium keyboard and mouse dispatch Input.dispatchKeyEvent and
// Input.dispatchMouseEvent), and returns the observed trace and gates.
//
// The page contract it relies on beyond Stage 74 is decision 0115:
// - trace transport: the launcher dispatches each standard-output chunk as a
//   bubbling `standardwasm-stdout` CustomEvent (detail: text) on #drop;
// - window surface: a top-level window's client area is an element with
//   `data-win32-client` (value: the HWND) whose box is the client rectangle;
// - close: the frame's close button carries `data-win32-close`.
// Until a launcher provides these, the run stops earlier and the driver
// reports which gate was not reached and why. It never treats a missing
// surface as a crash.
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { describeDivergence, gates, parseTrace } from "./trace-compare.mjs";

const terminalStates = ["finished", "unsupported", "framework-missing", "error"];
const stepTimeout = 30000;
const launchTimeout = 660000;

const keyNames = {
    Enter: "Enter", Tab: "Tab", Space: " ", Back: "Backspace", Escape: "Escape", Left: "ArrowLeft",
    Up: "ArrowUp", Right: "ArrowRight", Down: "ArrowDown", Home: "Home", End: "End", Delete: "Delete", F4: "F4"
};

export async function replayInEdge({ browser, launchUrl, publish, files, framework, script, reference, dpi, output }) {
    mkdirSync(output, { recursive: true });
    const context = await browser.newContext({ deviceScaleFactor: dpi / 96, viewport: { width: 1280, height: 900 } });
    const page = await context.newPage();
    const pageErrors = [];
    page.on("pageerror", error => pageErrors.push(error.message));
    try {
        await page.goto(launchUrl);
        await page.evaluate(() => {
            window.standardWasmTrace = "";
            document.addEventListener("standardwasm-stdout", event => { window.standardWasmTrace += event.detail; });
        });
        await page.locator("#files").setInputFiles(files.map(path => join(publish, path)));
        await page.waitForFunction(() => ["ready", "error"].includes(document.querySelector("#status").dataset.state));
        if (await state(page) === "error") return await finish({ state: "error", message: await page.locator("#status").textContent() });
        await page.locator("#framework").setInputFiles(framework);
        const started = Date.now();
        await page.getByRole("button", { name: "Run managed entry" }).click();

        // Either the launcher stops, or the fixture reaches its idle point (Timer) and input can start.
        // Bounded: a launcher that neither stops nor reaches Timer is reported, not waited on forever.
        // The launch page itself gives up after 600 s when framework files are supplied.
        const settled = await page.waitForFunction(states => states.includes(document.querySelector("#status").dataset.state) ||
            /"event":"Timer"/.test(window.standardWasmTrace), terminalStates, { timeout: launchTimeout }).then(() => true, () => false);
        const launchSeconds = (Date.now() - started) / 1000;
        if (!settled) return await finish({ state: "timeout", message: "The launcher neither stopped nor reached the fixture's Timer line within " +
            launchTimeout / 1000 + " s (status: " + await state(page) + ")." }, { launchSeconds });
        if (!/"event":"Timer"/.test(await traceText(page))) return await finish(await launcherResult(page), { launchSeconds });

        const replay = await replaySteps(page, script, output);
        return await finish(await launcherResult(page), { launchSeconds, replay });
    } catch (error) {
        // Awaited, so the finally block cannot close the page while finish still reads the trace.
        return await finish({ state: "driver-error", message: error.message });
    } finally {
        await context.close();
    }

    async function finish(launcher, extra = {}) {
        const text = await traceText(page).catch(() => "");
        writeFileSync(join(output, "trace.jsonl"), text);
        let trace;
        try { trace = parseTrace(text); }
        catch (error) { trace = []; launcher = { ...launcher, traceError: error.message }; }
        // Compilation succeeded once the launcher went past the compiler: a finished
        // run, or a running program that has produced trace output.
        const compiled = launcher.state === "finished" || trace.length > 0;
        const { gates: reached, divergence } = gates({ compiled, trace, reference });
        const result = { launcher, ...extra, pageErrors, gates: reached, divergence, stop: stopReason(launcher, reached, divergence) };
        writeFileSync(join(output, "edge.json"), JSON.stringify(result, null, 2) + "\n");
        return result;
    }
}

async function state(page) {
    return page.locator("#status").getAttribute("data-state");
}

async function traceText(page) {
    return page.evaluate(() => window.standardWasmTrace);
}

async function launcherResult(page) {
    const current = await state(page);
    const text = await page.locator("#status").textContent();
    if (current === "error" || !terminalStates.includes(current)) return { state: current ?? "unknown", message: text };
    const { state: launcherState, compilerStatus, diagnostic, exitCode, missingFramework } = JSON.parse(text);
    return { state: launcherState, compilerStatus, diagnostic, exitCode, missingFramework };
}

// Compiler status codes as the launcher reports them; -4 is decision 0080.
const statusMeaning = { [-2]: "unsupported construct", [-3]: "workspace exhausted", [-4]: "missing dependency" };

function stopReason(launcher, reached, divergence) {
    if (reached.trace === "passed") return null;
    if (reached.compiles !== "passed") {
        if (launcher.state === "unsupported")
            return "compiler stopped with status " + launcher.compilerStatus +
                (statusMeaning[launcher.compilerStatus] ? " (" + statusMeaning[launcher.compilerStatus] + ")" : "") +
                (launcher.diagnostic ? " at assembly " + launcher.diagnostic[0] + ", MethodDef row " + launcher.diagnostic[1] +
                    (launcher.diagnostic[2] >= 0 ? " IL_" + launcher.diagnostic[2].toString(16).padStart(4, "0") : "") : "");
        if (launcher.state === "framework-missing") return "launcher reported the framework missing";
        return "launcher " + launcher.state + ": " + String(launcher.message ?? "").split("\n")[0].slice(0, 300);
    }
    if (reached.run !== "passed") return "compiled, but Application.Run was not reached (" + launcher.state + ")";
    if (reached.window !== "passed") return "Application.Run was reached, but no form window was created";
    if (reached.paints !== "passed") return "the form window was created, but it did not paint";
    return describeDivergence(divergence);
}

/** Replays script steps against the window surface, mirroring WindowsCapture's semantics. */
async function replaySteps(page, script, output) {
    const steps = [];
    for (const step of script.steps) {
        const mark = (await events(page)).length;
        if (step.wait) await waitFor(page, step.wait, 1, 0);
        else if (step.dialog) {
            // An owned modal window is a second top-level client surface.
            await page.waitForFunction(() => document.querySelectorAll("[data-win32-client]").length > 1, null, { timeout: stepTimeout });
        } else if (step.capture) {
            const surface = page.locator("[data-win32-client]").first();
            await surface.screenshot({ path: join(output, step.capture + ".png") });
        } else if (step.click) {
            const { x, y } = await clientPoint(page, step.click, step.at);
            await page.mouse.click(x, y, { clickCount: step.double ? 2 : 1 });
        } else if (step.type) {
            for (const character of step.type) await key(page, character, "down" in step ? step.down : "KeyDown");
        } else if (step.key) {
            await key(page, keyNames[step.key] ?? step.key, "down" in step ? step.down : "KeyDown");
        } else if (step.close) {
            await page.locator("[data-win32-close]").first().click();
        } else throw Error("Unknown script step " + JSON.stringify(step));
        if (step.until) await waitFor(page, step.until, step.count ?? 1, mark);
        steps.push(step);
    }
    return { steps: steps.length };
}

/** Key down, wait until the program handled it, key up: the order WindowsCapture uses. */
async function key(page, name, down) {
    const mark = (await events(page)).length;
    await page.keyboard.down(name);
    // "down": null marks a key with no traced effect. WindowsCapture synchronizes on the UI
    // thread there; the page has no equivalent idle signal yet, so this waits briefly instead.
    if (down === null) await page.waitForTimeout(250);
    else await waitFor(page, down, 1, mark);
    await page.keyboard.up(name);
}

async function events(page) {
    return parseTrace(await traceText(page));
}

async function waitFor(page, spec, count, from) {
    const [name, target] = spec.split(":");
    await page.waitForFunction(({ name, target, count, from }) => {
        const lines = window.standardWasmTrace.split(/\r?\n/).filter(Boolean).slice(from).map(line => JSON.parse(line));
        return lines.filter(e => e.event === name && (!target || e.target === target)).length >= count;
    }, { name, target, count, from }, { timeout: stepTimeout });
}

/** Maps a control's center (form client coordinates from the Layout event) to page coordinates. */
async function clientPoint(page, name, at) {
    const trace = await events(page);
    const layout = trace.findLast(event => event.event === "Layout");
    const control = layout?.controls.find(item => item.name === name);
    if (!control) throw Error("The Layout event has no control " + name);
    const [left, top, width, height] = control.bounds;
    const client = trace.at(-1).client;
    const box = await page.locator("[data-win32-client]").first().boundingBox();
    if (!box) throw Error("The form has no client surface on the page.");
    // Client coordinates are device pixels at the fixture's DPI; the box is in CSS pixels.
    const scale = box.width / client[0];
    // The same integer center WindowsCapture uses.
    const [dx, dy] = at ?? [Math.floor(width / 2), Math.floor(height / 2)];
    // Aim at the middle of the device pixel, so rounding of fractional CSS coordinates at
    // non-integer scale factors still lands inside it.
    return { x: box.x + (left + dx + 0.5) * scale, y: box.y + (top + dy + 0.5) * scale };
}
