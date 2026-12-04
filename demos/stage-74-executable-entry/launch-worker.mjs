// The launcher's worker. The page posts its job as soon as it creates the worker, so the
// "message" listener must exist before anything slow runs. launch.mjs is therefore imported
// dynamically: its graph includes modules with top-level await (gdi-glyphs.mjs and
// uxtheme-host.mjs decode their Windows snapshots at load), and with a static import Edge
// delivered the job before the listener was registered, which dropped it (lane F's bisect, #329).
// verify-launch-worker.mjs checks this in Edge.
const launchModule = import("./launch.mjs");
// A failed run reports its stack's first lines (below); keep enough frames to show a recursion's cycle.
Error.stackTraceLimit = 100;
// A load failure is reported to the job that awaits it; until then it is not an unhandled rejection.
launchModule.catch(() => {});

self.addEventListener("message", async ({ data }) => {
    try {
        const { runManagedEntry } = await launchModule;
        const response = await fetch("/StandardWasm.Compiler.wasm");
        if (!response.ok) throw Error("The self-hosted compiler is unavailable.");
        // Workers do not expose the top-level window's display information.
        const { displayCapabilities, traps, prebuilt: usePrebuilt, stopAtIdle, ...selection } = data;
        // A natively compiled module and its trap list (winforms:traps), instead of compiling in the page.
        let prebuilt, icu;
        // Progress lines for long runs (a large prebuilt module); the page logs them.
        const progress = text => self.postMessage({ progress: text });
        if (usePrebuilt) {
            progress("fetching the prebuilt module");
            const [module, list] = await Promise.all(["/prebuilt/module.wasm", "/prebuilt/traps.json"].map(path => fetch(path)));
            if (!module.ok || !list.ok) throw Error("The prebuilt module or its trap list is unavailable.");
            prebuilt = { code: new Uint8Array(await module.arrayBuffer()), traps: await list.json() };
            // #232 (lane C3b): the compiled bundle, when served, gives resource lookups the module's own image order.
            const bundle = await fetch("/prebuilt/bundle.bin");
            if (bundle.ok) prebuilt.bundle = new Uint8Array(await bundle.arrayBuffer());
            progress("prebuilt module: " + prebuilt.code.length + " bytes, " + prebuilt.traps.length + " traps");
            // Decision 0123: the ICU sidecar and its data, when the server offers them (winforms:traps does).
            const [sidecar, data] = await Promise.all(["/prebuilt/icu-sidecar.wasm", "/prebuilt/icudt.dat"].map(path => fetch(path)));
            if (sidecar.ok && data.ok) {
                const { createIcuSidecar } = await import("./icu-sidecar.mjs");
                icu = createIcuSidecar(await WebAssembly.compile(await sidecar.arrayBuffer()), new Uint8Array(await data.arrayBuffer()));
                progress("ICU sidecar ready");
            } else progress("no ICU sidecar: culture-dependent code fails at its ICU load");
        }
        const onWinEvent = event => self.postMessage({ winEvent: event });
        // The presenter (decision 0128) posts window scenes and transferred frames to the page.
        const present = (message, transfer) => self.postMessage(message, transfer);
        self.postMessage({ result: await runManagedEntry(await response.arrayBuffer(), selection,
            { displayCapabilities, onWinEvent, present, traps, prebuilt, progress, stopAtIdle: !!stopAtIdle, ...(icu ? { icu } : {}) }) });
    } catch (error) {
        // A thrown non-Error (a WebAssembly.Exception) has no message; always send text.
        // A host error (a RangeError stack overflow, for example) keeps its stack's first lines, which
        // name the generated functions when the module has a name section.
        const stack = error?.stack ? "\n" + error.stack.split("\n").slice(1, 101).join("\n") : "";
        self.postMessage({ error: (error?.message || String(error)) + stack });
    }
});
