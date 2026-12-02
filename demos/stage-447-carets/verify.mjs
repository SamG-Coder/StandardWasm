import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 447 (#329 lane C3, decision 0147): the caret. The Windows x86 CLR runs the fixture against
// three hidden popups, which fixes the API's state rules. Edge replays those operations, then checks
// the documented drawing in a visible browser window: the inverted rectangle, the blink at
// GetCaretBlinkTime, HideCaret, SetCaretPos, BeginPaint/EndPaint, DestroyCaret, and no pixels in a
// hidden window.
const stage = join(root, "demos/stage-447-carets");
const evidence = join(root, "artifacts/stage-447-carets");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "Carets", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
// The typed native thunks raise CoreLib exceptions, so CoreLib is bundled.
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState, modules) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compilerBytes);
    const encoder = new TextEncoder();
    function upload(bytes) {
        const target = tool.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) tool.SetByte(target, i, bytes[i]);
        return target;
    }
    const packed = new Uint8Array(images.reduce((size, image) => size + 4 + image.length, 0));
    let offset = 0;
    for (const image of images) {
        new DataView(packed.buffer).setUint32(offset, image.length, true);
        packed.set(image, offset + 4);
        offset += 4 + image.length;
    }
    const bundle = upload(packed), source = upload(images[0]);
    const row = name => tool.FindRow(source, upload(encoder.encode(name)));
    function manifest(names) {
        const parts = names.map(name => {
            const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
            const view = new DataView(record.buffer);
            view.setUint32(0, row(name), true);
            view.setUint32(4, bytes.length, true);
            record.set(bytes, 8);
            return record;
        });
        const all = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
        let at = 0;
        for (const part of parts) { all.set(part, at); at += part.length; }
        return upload(all);
    }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const location = () => [0, 1, 2].map(index => tool.ReadDiagnostic(diagnostic, index));
    const names = ["CaretError", "SetCaretError", "CreateWindowCaret", "MoveCaret", "ReadCaretPosition", "CaretX", "CaretY",
        "ShowWindowCaret", "HideWindowCaret", "DestroyThreadCaret", "CaretBlinkTime", "DestroyCaretOwner", "Begin", "End"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["CreateCaret", "SetCaretPos", "GetCaretPos", "ShowCaret", "HideCaret", "DestroyCaret", "GetCaretBlinkTime"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState, modules);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState, { sharedWindowSurfaces, caretState }) {
        const windows = createWindowState();
        const handles = { zero: 0, invalid: -99 };
        for (const key of ["A", "B", "C"]) handles[key] = windows.register(0x80000000, () => 0);
        // The drawing checks: a visible popup V and a hidden popup H, 100 x 50, without a frame.
        handles.V = windows.register(0x90000000, () => 0);
        handles.H = windows.register(0x80000000, () => 0);
        windows.setWindowGeometry(handles.V, [100, 100, 200, 150], [100, 100, 200, 150]);
        windows.setWindowGeometry(handles.H, [300, 100, 400, 150], [300, 100, 400, 150]);
        const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
        const results = [];
        const record = call => {
            guest.SetCaretError(789);
            const result = call();
            return { result, error: guest.CaretError() };
        };
        for (const op of oracle.operations) {
            const a = op.args;
            switch (op.kind) {
                case "create": results.push(record(() => guest.CreateWindowCaret(handles[a.target], a.bitmap, a.width, a.height))); break;
                case "move": results.push(record(() => guest.MoveCaret(a.x, a.y))); break;
                case "show": results.push(record(() => guest.ShowWindowCaret(handles[a.target]))); break;
                case "hide": results.push(record(() => guest.HideWindowCaret(handles[a.target]))); break;
                case "destroy": results.push(record(() => guest.DestroyThreadCaret())); break;
                case "blink": results.push(record(() => guest.CaretBlinkTime())); break;
                case "destroy-owner": results.push(record(() => guest.DestroyCaretOwner(handles[a.target]))); break;
                case "position": {
                    const entry = record(() => guest.ReadCaretPosition(-77, -88));
                    results.push({ ...entry, x: guest.CaretX(), y: guest.CaretY() });
                    break;
                }
                default: throw Error("Unknown operation " + op.kind);
            }
        }

        // Drawing (documented, not recorded).
        const fill = 0x00336699, inverted = 0x00cc9966;
        const surfaces = sharedWindowSurfaces(windows);
        const visibleSurface = surfaces.clientDC(handles.V).surface, hiddenSurface = surfaces.clientDC(handles.H).surface;
        for (const surface of [visibleSurface, hiddenSurface])
            surface.write(0, 0, surface.width, surface.height, new Uint32Array(surface.width * surface.height).fill(fill));
        // DSTINVERT inverts the whole dword, as GDI does on a 32-bpp DIB; the colour is the low 24 bits.
        const pixel = (x, y) => visibleSurface.read(x, y, 1, 1)[0] & 0xffffff;
        const caret = caretState(windows);
        const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
        const memory = windows.guestMemory();
        const paint = memory.grow(1) * 65536;
        const checks = {};
        const untouched = surface => surface.read(0, 0, surface.width, surface.height).every(value => value === fill);
        const rect = (x, y) => [pixel(x, y), pixel(x + 1, y), pixel(x + 2, y), pixel(x, y + 9), pixel(x, y + 10)];
        const blinkTime = guest.CaretBlinkTime();

        guest.CreateWindowCaret(handles.V, 0, 2, 10);
        guest.MoveCaret(4, 5);
        checks.createdHidden = { pixels: rect(4, 5), drawn: caret.drawnRects() };
        guest.ShowWindowCaret(handles.V);
        checks.shown = { pixels: rect(4, 5), drawn: caret.drawnRects() };
        await sleep(blinkTime / 2);
        checks.halfBlink = pixel(4, 5);
        await sleep(blinkTime);
        checks.oneBlink = pixel(4, 5);
        await sleep(blinkTime);
        checks.twoBlinks = pixel(4, 5);
        checks.paintBegin = { result: guest.Begin(handles.V, paint) !== 0, pixel: pixel(4, 5), drawn: caret.drawnRects() };
        await sleep(blinkTime * 1.5);
        checks.whilePainting = pixel(4, 5);
        checks.paintEnd = { result: guest.End(handles.V, paint), pixel: pixel(4, 5) };
        guest.HideWindowCaret(handles.V);
        checks.hidden = { pixel: pixel(4, 5), drawn: caret.drawnRects() };
        await sleep(blinkTime * 1.5);
        checks.hiddenLater = pixel(4, 5);
        guest.ShowWindowCaret(handles.V);
        await sleep(blinkTime / 2);
        guest.MoveCaret(20, 5);
        checks.moved = { old: pixel(4, 5), now: pixel(20, 5), drawn: caret.drawnRects() };
        // A move restarts the blink: the caret is on for a whole period from the move.
        await sleep(blinkTime * 0.75);
        checks.movedLater = pixel(20, 5);
        guest.MoveCaret(98, 45);
        checks.clipped = caret.drawnRects();
        guest.DestroyThreadCaret();
        checks.destroyed = { clean: untouched(visibleSurface), drawn: caret.drawnRects() };
        guest.CreateWindowCaret(handles.V, 0, 0, 0);
        guest.MoveCaret(1, 1);
        guest.ShowWindowCaret(handles.V);
        checks.defaultSize = caret.drawnRects();
        guest.CreateWindowCaret(handles.H, 0, 2, 10);
        checks.replaced = untouched(visibleSurface);
        guest.ShowWindowCaret(handles.H);
        const hiddenDrawn = caret.drawnRects();
        await sleep(blinkTime * 2.5);
        checks.hiddenWindow = { drawn: hiddenDrawn, clean: untouched(hiddenSurface) };
        guest.DestroyThreadCaret();
        let diagnostic = null;
        try { guest.CreateWindowCaret(handles.V, 1, 2, 10); } catch (error) { diagnostic = String(error.message ?? error); }
        checks.grayCaret = diagnostic;
        return { results, checks };
    }
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const assets = new Map([["/fixture.dll", fixture], ...companions.map((bytes, i) => ["/companion-" + i + ".dll", bytes])]);
    await page.route("**/*.dll", route => {
        const bytes = assets.get(new URL(route.request().url()).pathname);
        return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
    });
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, oracle, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");
        const { sharedWindowSurfaces } = await import("/launch/window-surfaces.mjs");
        const { caretState } = await import("/launch/window-caret.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState, { sharedWindowSurfaces, caretState });
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected ?? null, `Windows parity for operation ${index} (${JSON.stringify({ ...operation, expected: undefined })})`);
    const on = 0x00cc9966, off = 0x00336699;
    const { checks } = edge;
    assert.deepEqual(checks.createdHidden, { pixels: [off, off, off, off, off], drawn: null }, "CreateCaret makes a hidden caret");
    assert.deepEqual(checks.shown, { pixels: [on, on, off, on, off], drawn: [[4, 5, 6, 15]] }, "ShowCaret inverts the 2 x 10 caret at (4, 5)");
    assert.deepEqual([checks.halfBlink, checks.oneBlink, checks.twoBlinks], [on, off, on], "the caret blinks at GetCaretBlinkTime");
    assert.deepEqual(checks.paintBegin, { result: true, pixel: off, drawn: null }, "BeginPaint hides the caret");
    assert.equal(checks.whilePainting, off, "no blink between BeginPaint and EndPaint");
    assert.deepEqual(checks.paintEnd, { result: 1, pixel: on }, "EndPaint shows the caret again");
    assert.deepEqual(checks.hidden, { pixel: off, drawn: null }, "HideCaret restores the pixels");
    assert.equal(checks.hiddenLater, off, "a hidden caret does not blink");
    assert.deepEqual(checks.moved, { old: off, now: on, drawn: [[20, 5, 22, 15]] }, "SetCaretPos moves the inversion");
    assert.equal(checks.movedLater, on, "SetCaretPos restarts the blink");
    assert.deepEqual(checks.clipped, [[98, 45, 100, 50]], "the caret is clipped to the client area");
    assert.deepEqual(checks.destroyed, { clean: true, drawn: null }, "DestroyCaret restores every pixel");
    assert.deepEqual(checks.defaultSize, [[1, 1, 2, 2]], "a zero size is SM_CXBORDER x SM_CYBORDER");
    assert.equal(checks.replaced, true, "CreateCaret on another window removes the old caret's pixels");
    assert.deepEqual(checks.hiddenWindow, { drawn: [], clean: true }, "a caret in a hidden window draws nothing");
    assert.match(checks.grayCaret ?? "", /CreateCaret with a gray caret is not implemented/, "a gray caret is a located diagnostic");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length, drawing: edge.checks
    }, null, 2) + "\n");
    console.log(`Carets matched ${oracle.operations.length} Windows x86 operations, and ${Object.keys(edge.checks).length} drawing checks passed, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
