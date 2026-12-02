import assert from "node:assert/strict";
import { mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { serveLaunch } from "./launch-server.mjs";

// The launch worker must accept a job posted the moment it is created, as the intake page posts
// one (stage-73-executable-intake/web/intake-ui.mjs). Its import graph has modules with top-level
// await (gdi-glyphs.mjs and uxtheme-host.mjs decode snapshots at load). A worker whose "message"
// listener waits for that graph misses the job in Edge and never answers (lane F's bisect to
// 48c42be1, #329). Any answer passes: the compiler served here is not WebAssembly, so the worker
// reports an error. No desktop UI is involved.
const directory = mkdtempSync(join(tmpdir(), "launch-worker-"));
const compiler = join(directory, "not-a-compiler.wasm");
writeFileSync(compiler, "not wasm");
const { url, close } = await serveLaunch(0, compiler);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.goto(url);
    const reply = await page.evaluate(() => new Promise(resolve => {
        const worker = new Worker("/launch/launch-worker.mjs", { type: "module" });
        const timer = setTimeout(() => resolve({ timeout: true }), 30000);
        worker.onmessage = ({ data }) => { clearTimeout(timer); resolve(data); };
        worker.onerror = event => { clearTimeout(timer); resolve({ workerError: event.message }); };
        worker.postMessage({});            // immediately, before the worker's imports settle
    }));
    assert.ok(!reply.timeout, "the launch worker never answered a job posted at creation");
    assert.ok(!reply.workerError, "the launch worker failed to load: " + reply.workerError);
    assert.ok(typeof reply.error === "string", "expected the worker's error reply, got " + JSON.stringify(reply));
    console.log("Edge " + browser.version() + ": the launch worker answered a job posted at creation (" + reply.error.slice(0, 60) + ").");
} finally {
    await browser.close();
    await close();
}
