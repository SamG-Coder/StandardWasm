// Measure what loading a large generated module costs in headless Edge (no desktop window), before
// running it: compile time streamed and buffered, the module's import/export counts, and the peak
// memory of the Edge processes. #232: the WinForms trapping build is about 140 MB.
//   node scripts/wasm-load-probe.mjs <module.wasm> [--js-flags "<V8 flags>"] [--buffered-only]
// V8 flags compare tiering, for example "--liftoff-only", "--no-liftoff" or "--no-wasm-lazy-compilation".
import { execFileSync } from "node:child_process";
import { readFileSync, statSync } from "node:fs";
import { createServer } from "node:http";
import { chromium } from "playwright-core";

const path = process.argv[2];
if (!path) throw Error("Usage: node scripts/wasm-load-probe.mjs <module.wasm> [--js-flags \"...\"] [--buffered-only]");
const flagIndex = process.argv.indexOf("--js-flags");
const jsFlags = flagIndex > 0 ? process.argv[flagIndex + 1] : "";
const bufferedOnly = process.argv.includes("--buffered-only");
// --timeout <seconds>: report and close Edge if the compiles take longer (default 600).
const timeoutIndex = process.argv.indexOf("--timeout");
const limit = (timeoutIndex > 0 ? Number(process.argv[timeoutIndex + 1]) : 600) * 1000;
const bytes = readFileSync(path);

// A local server, so compileStreaming reads a real application/wasm response.
const server = createServer((request, response) => {
    if (request.url === "/module.wasm") {
        response.writeHead(200, { "content-type": "application/wasm", "content-length": bytes.length });
        response.end(bytes);
    } else {
        response.writeHead(200, { "content-type": "text/html" });
        response.end("<!doctype html><title>wasm load probe</title>");
    }
});
await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
const origin = "http://127.0.0.1:" + server.address().port;

// Peak working set of every headless Edge process, in MB (Windows).
function edgePeakMegabytes() {
    try {
        const text = execFileSync("powershell", ["-NoProfile", "-Command",
            "(Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object { $_.CommandLine -match 'headless' } | " +
            "ForEach-Object { (Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue).PeakWorkingSet64 } | Measure-Object -Sum).Sum"],
            { encoding: "utf8" });
        return Math.round(Number(text.trim()) / 1048576);
    } catch { return null; }
}

const args = jsFlags ? ["--js-flags=" + jsFlags] : [];
const browser = await chromium.launch({ channel: "msedge", args }); // headless: no desktop window
const report = { module: path, megabytes: Math.round(statSync(path).size / 1048576 * 10) / 10, jsFlags, edge: browser.version() };
const watchdog = setTimeout(() => {
    report.timedOut = limit / 1000 + " s";
    report.edgePeakMegabytes = edgePeakMegabytes();
    console.log(JSON.stringify(report, null, 2));
    browser.close().finally(() => process.exit(2));
}, limit);
try {
    const page = await browser.newPage();
    page.on("crash", () => { report.crashed = true; });
    await page.goto(origin + "/");
    const measure = async ({ streaming }) => {
        const started = performance.now();
        try {
            const module = streaming
                ? await WebAssembly.compileStreaming(fetch("/module.wasm"))
                : await WebAssembly.compile(await (await fetch("/module.wasm")).arrayBuffer());
            const milliseconds = Math.round(performance.now() - started);
            return { milliseconds, imports: WebAssembly.Module.imports(module).length,
                exports: WebAssembly.Module.exports(module).length };
        } catch (error) {
            return { milliseconds: Math.round(performance.now() - started), error: String(error).slice(0, 500) };
        }
    };
    if (!bufferedOnly) report.streaming = await page.evaluate(measure, { streaming: true });
    report.buffered = await page.evaluate(measure, { streaming: false });
    report.edgePeakMegabytes = edgePeakMegabytes();
} catch (error) {
    report.error = String(error).slice(0, 500);
} finally {
    // Never leave headless Edge running (#329).
    clearTimeout(watchdog);
    await browser.close();
    server.close();
}
console.log(JSON.stringify(report, null, 2));
