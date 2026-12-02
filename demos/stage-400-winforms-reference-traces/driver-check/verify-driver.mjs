// Checks the Stage 400 Edge replay driver against mock-launcher.html, which implements the
// decision 0115 page hooks. Real launchers stop before Application.Run today, so this is the
// only check of the driver's input, coordinate mapping, waits, capture and close paths.
//
//   node demos/stage-400-winforms-reference-traces/driver-check/verify-driver.mjs
import assert from "node:assert/strict";
import { createServer } from "node:http";
import { existsSync, mkdirSync, mkdtempSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright-core";
import { replayInEdge } from "../edge-replay.mjs";
import { comparable } from "../trace-compare.mjs";

const here = fileURLToPath(new URL(".", import.meta.url));
const page = readFileSync(join(here, "mock-launcher.html"));
const server = createServer((request, response) => response.writeHead(200, { "Content-Type": "text/html" }).end(page));
await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
const launchUrl = "http://127.0.0.1:" + server.address().port + "/";
// A fresh clone has no artifacts/ directory yet.
const artifacts = join(here, "../../../artifacts");
mkdirSync(artifacts, { recursive: true });
const output = mkdtempSync(join(artifacts, "driver-check-"));
const edge = "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe";
const browser = await chromium.launch({ executablePath: process.env.BROWSER_PATH || (existsSync(edge) ? edge : undefined) });

const script = { steps: [
    { wait: "Timer" },
    { capture: "initial" },
    { click: "apply", until: "Click:apply" },
    { type: "ok", until: "KeyUp:apply", count: 2 },
    { key: "Enter", until: "KeyUp:apply" },
    { close: true, until: "FormClosed:form" }
] };

// The trace the mock form must produce for this script, in the comparable form.
function expected(dpi) {
    const scale = dpi / 96, client = [Math.round(200 * scale), Math.round(80 * scale)];
    const button = [Math.round(20 * scale), Math.round(20 * scale), Math.round(75 * scale), Math.round(25 * scale)];
    const center = { x: Math.floor(button[2] / 2), y: Math.floor(button[3] / 2) };
    const line = (event, target, focus, extra = {}) => ({ event, ...(target ? { target } : {}), client, focus, ...extra });
    const keys = (char, code) => [line("KeyDown", "apply", "apply", { key: code }),
        ...(char ? [line("KeyPress", "apply", "apply", { char })] : []), line("KeyUp", "apply", "apply", { key: code })];
    return [
        line("Main", null, null), line("Run", null, null), line("HandleCreated", "form", null), line("Load", "form", null, { dpi }),
        line("Shown", "form", null), line("Layout", "form", null, { controls: [{ name: "apply", bounds: button, text: "Apply" }] }),
        line("BeginInvoke", "form", null), line("Timer", "form", null),
        line("MouseDown", "apply", "apply", center), line("Click", "apply", "apply"), line("MouseUp", "apply", "apply", center),
        ...keys("o", 79), ...keys("k", 75), ...keys(null, 13),
        line("FormClosing", "form", "apply", { reason: 3 }), line("FormClosed", "form", "apply", { reason: 3 }), line("Exit", null, null)
    ].map(event => ({ ...event, seq: 0 }));
}

try {
    for (const dpi of [96, 144]) {
        const reference = expected(dpi);
        const result = await replayInEdge({ browser, launchUrl, publish: here, files: ["mock-launcher.html"], framework: [],
            script, reference, dpi, output: join(output, "dpi-" + dpi) });
        assert.deepEqual(result.gates, { compiles: "passed", run: "passed", window: "passed", paints: "passed", trace: "passed" },
            JSON.stringify(result, null, 2));
        assert.ok(existsSync(join(output, "dpi-" + dpi, "initial.png")));

        // A reference that differs in one field must report that event as the first divergence.
        const altered = reference.map(event => event.event === "Click" ? { ...event, target: "other" } : event);
        const mismatch = await replayInEdge({ browser, launchUrl, publish: here, files: ["mock-launcher.html"], framework: [],
            script, reference: altered, dpi, output: join(output, "mismatch-" + dpi) });
        assert.equal(mismatch.gates.trace, "failed");
        assert.equal(mismatch.divergence.index, comparable(altered).findIndex(event => event.event === "Click"));
        assert.match(mismatch.stop, /^first divergence at comparable event \d+: expected .*"other"/);
    }
    console.log("Stage 400 driver check: the mock launcher's replay passed every gate at 96 and 144 DPI, " +
        "and an altered reference reported its first divergence.");
} finally {
    await browser.close();
    server.close();
}
