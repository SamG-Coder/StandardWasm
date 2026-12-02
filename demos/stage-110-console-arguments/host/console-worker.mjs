// The page posts its job as soon as it creates this worker, so the "message" listener must exist
// before the launch graph evaluates: resource-host.mjs pulls in modules with top-level await
// (gdi-glyphs.mjs, uxtheme-host.mjs), and with a static import Edge delivered the job before the
// listener existed (lane F, #329). The launch module is therefore imported dynamically.
const launchModule = import("./console-launch.mjs");
// A load failure is reported to the job that awaits it; until then it is not an unhandled rejection.
launchModule.catch(() => {});

self.addEventListener("message", async ({ data }) => {
    try {
        const response = await fetch("/StandardWasm.Compiler.wasm");
        if (!response.ok) throw Error("The self-hosted compiler is unavailable.");
        const { runConsoleEntry } = await launchModule;
        self.postMessage({ result: await runConsoleEntry(await response.arrayBuffer(), data) });
    } catch (error) {
        self.postMessage({ error: error.message });
    }
});
