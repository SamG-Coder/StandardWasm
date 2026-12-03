// The launcher's worker. The page posts its job as soon as it creates the worker, so the
// "message" listener must exist before anything slow runs. launch.mjs is therefore imported
// dynamically: its graph includes modules with top-level await (gdi-glyphs.mjs and
// uxtheme-host.mjs decode their Windows snapshots at load), and with a static import Edge
// delivered the job before the listener was registered, which dropped it (lane F's bisect, #329).
// verify-launch-worker.mjs checks this in Edge.
const launchModule = import("./launch.mjs");
// A load failure is reported to the job that awaits it; until then it is not an unhandled rejection.
launchModule.catch(() => {});

self.addEventListener("message", async ({ data }) => {
    try {
        const { runManagedEntry } = await launchModule;
        const response = await fetch("/StandardWasm.Compiler.wasm");
        if (!response.ok) throw Error("The self-hosted compiler is unavailable.");
        // Workers do not expose the top-level window's display information.
        const { displayCapabilities, traps, ...selection } = data;
        const onWinEvent = event => self.postMessage({ winEvent: event });
        // The presenter (decision 0128) posts window scenes and transferred frames to the page.
        const present = (message, transfer) => self.postMessage(message, transfer);
        self.postMessage({ result: await runManagedEntry(await response.arrayBuffer(), selection, { displayCapabilities, onWinEvent, present, traps }) });
    } catch (error) {
        self.postMessage({ error: error.message });
    }
});
