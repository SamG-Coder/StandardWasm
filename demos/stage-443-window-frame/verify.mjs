import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 443 (#329 lane C3, decision 0129): the non-client frame. Edge replays the Windows x86 oracle,
// recorded once with hidden windows at -32000 in a DPI-unaware process: the frame metrics,
// AdjustWindowRectEx, DefWindowProcW(WM_NCCALCSIZE), WM_NCHITTEST over a dense grid of five framed
// styles and every row of three fixed-frame heights, and WM_SYSCOMMAND(SC_CLOSE).
const stage = join(root, "demos/stage-443-window-frame");
const evidence = join(root, "artifacts/stage-443-window-frame");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "WindowFrame", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState) {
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
            new DataView(record.buffer).setUint32(0, row(name), true);
            new DataView(record.buffer).setUint32(4, bytes.length, true);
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
    const names = ["FrameError", "SetFrameError", "DefaultFrame", "FrameMetric", "Adjust", "CalculateClient",
        "AdjustedLeft", "AdjustedTop", "AdjustedRight", "AdjustedBottom"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["GetSystemMetrics", "AdjustWindowRectEx", "DefWindowProcW"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return { results: await replay(), drawn: await drawn() };

    // Documented design (decision 0129): a shown 300x200 WS_OVERLAPPEDWINDOW at the screen origin,
    // painted through DefWindowProcW(WM_NCPAINT), then WM_NCACTIVATE(TRUE); the pixels are read back
    // from the launch's shared window surface.
    async function drawn() {
        const { sharedWindowSurfaces } = await import("/launch/window-surfaces.mjs");
        const windows = createWindowState();
        let guest;
        const hwnd = windows.register(0x10cf0000, (msg, wParam, lParam) => guest.DefaultFrame(hwnd, msg, wParam, lParam), { extendedStyle: 0x100 });
        windows.setWindowGeometry(hwnd, [0, 0, 300, 200], [8, 31, 292, 192]);
        windows.setWindowTitle(hwnd, "Frame");
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const surface = () => sharedWindowSurfaces(windows).windowSurface(hwnd);
        const pixel = (x, y) => surface().read(x, y, 1, 1)[0] >>> 0;
        function sample() {
            let title = 0;
            for (let y = 12; y < 28; y++) for (let x = 31; x < 90; x++) if (pixel(x, y) !== 0xffffff) title++;
            return { border: pixel(7, 100), bottom: pixel(150, 192), margin: pixel(2, 100), caption: pixel(200, 12),
                close: pixel(275, 19), maximize: pixel(241, 14), minimize: pixel(206, 19), title };
        }
        const paintResult = guest.DefaultFrame(hwnd, 0x85, 1, 0) | 0;
        const inactive = sample();
        const activateResult = guest.DefaultFrame(hwnd, 0x86, 1, 0) | 0;
        // The active frame as a PNG for the evidence folder (undrawn margin pixels shown as is).
        const canvas = document.createElement("canvas");
        canvas.width = 300;
        canvas.height = 200;
        const image = canvas.getContext("2d").createImageData(300, 200);
        surface().read(0, 0, 300, 200).forEach((value, i) => image.data.set([value >>> 16 & 0xff, value >>> 8 & 0xff, value & 0xff, 255], 4 * i));
        canvas.getContext("2d").putImageData(image, 0, 0);
        return { paintResult, inactive, activateResult, active: sample(), png: canvas.toDataURL("image/png") };
    }

    async function replay() {
        const windows = createWindowState();
        const log = [];
        const handles = {};
        const name = hwnd => hwnd === 0 ? "zero" : Object.keys(handles).find(key => handles[key] === hwnd) ?? "other";
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            log.push({ window: self, msg, detail: [wParam | 0, msg === 0x83 ? 0 : lParam | 0] });
            return guest.DefaultFrame(handles[self], msg, wParam, lParam);
        };
        const off = -32000;
        const open = (key, style, extendedStyle, outer, client) => {
            handles[key] = windows.register(style, procedure(key), { extendedStyle });
            windows.setWindowGeometry(handles[key], outer, client);
            return handles[key];
        };
        for (const key of ["F", "G", "T", "K", "D"]) {
            const { style, extendedStyle, outer, client } = oracle.initial[key];
            open(key, style, extendedStyle, outer, client);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const pack = (x, y) => ((x & 0xffff) | (y << 16)) | 0;
        const adjusted = () => [guest.AdjustedLeft(), guest.AdjustedTop(), guest.AdjustedRight(), guest.AdjustedBottom()];
        const results = [];
        for (const op of oracle.operations) {
            switch (op.kind) {
                case "metric": results.push(guest.FrameMetric(op.index)); break;
                case "adjust": {
                    guest.SetFrameError(789);
                    const result = guest.Adjust(10, 20, 110, 220, op.style, op.menu, op.extendedStyle);
                    results.push({ result, rect: adjusted() });
                    break;
                }
                case "calculate": {
                    const result = guest.CalculateClient(handles[op.target], 100, 50, 500, 350) | 0;
                    results.push({ result, rect: adjusted(), log: log.splice(0) });
                    break;
                }
                case "hit-grid": {
                    const h = handles[op.target];
                    const grid = op.rows.map(y => op.columns.map(x => guest.DefaultFrame(h, 0x84, 0, pack(off + x, off + y)) | 0));
                    results.push({ grid, log: log.splice(0) });
                    break;
                }
                case "fixed-edge": {
                    const h = open("edge" + op.height, 0x00c80000, 0x100, [off, off, off + 400, off + op.height],
                        [off + 8, off + 31, off + 392, off + op.height - 8]);
                    results.push(Array.from({ length: op.height }, (_, y) =>
                        Array.from({ length: 9 }, (_, x) => guest.DefaultFrame(h, 0x84, 0, pack(off + x, off + y)) | 0)));
                    log.splice(0);
                    break;
                }
                case "sys-close": {
                    const h = open("X", 0x04cf0000, 0x100, [off, off, off + 200, off + 100], [off + 8, off + 31, off + 192, off + 92]);
                    guest.SetFrameError(789);
                    const result = guest.DefaultFrame(h, 0x112, 0xf060, 0) | 0;
                    results.push({ result, log: log.splice(0), alive: windows.hasWindow(h) ? 1 : 0 });
                    break;
                }
                default: throw Error("Unknown operation " + op.kind);
            }
        }
        return results;
    }
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const images = [fixture, ...companions];
    const assets = new Map(images.map((bytes, i) => ["/image-" + i + ".dll", bytes]));
    await page.route("**/*.dll", route => {
        const bytes = assets.get(new URL(route.request().url()).pathname);
        return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
    });
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, oracle, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState);
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    let points = 0;
    const { results, drawn } = edge;
    for (const [index, operation] of oracle.operations.entries()) {
        if (operation.kind === "hit-grid") {
            // Report the first differing point, not the whole grid.
            operation.rows.forEach((y, row) => operation.columns.forEach((x, column) => assert.equal(results[index].grid[row][column],
                operation.expected.grid[row][column], `WM_NCHITTEST of ${operation.target} at (${x}, ${y})`)));
            assert.deepEqual(results[index].log, operation.expected.log, `messages of the ${operation.target} hit tests`);
            points += operation.rows.length * operation.columns.length;
        } else if (operation.kind === "fixed-edge") {
            operation.expected.forEach((row, y) => assert.deepEqual(results[index][y], row, `fixed frame of height ${operation.height}, row ${y}`));
            points += operation.expected.length * 9;
        } else assert.deepEqual(results[index], operation.expected, `Windows parity for operation ${index} (${operation.kind} ${operation.index ?? operation.target ?? ""})`);
    }
    // The documented frame design: COLOR_INACTIVEBORDER/COLOR_ACTIVEBORDER border, a COLOR_WINDOW
    // caption, COLOR_GRAYTEXT/COLOR_CAPTIONTEXT title and glyphs, an undrawn resize margin.
    const rgb = colorRef => ((colorRef & 0xff) << 16 | (colorRef & 0xff00) | (colorRef >>> 16 & 0xff)) >>> 0;
    assert.equal(drawn.paintResult, 0, "DefWindowProcW(WM_NCPAINT) returns 0");
    assert.equal(drawn.activateResult, 1, "DefWindowProcW(WM_NCACTIVATE) returns TRUE");
    for (const [state, border, text] of [["inactive", 0xfcf7f4, 0x6d6d6d], ["active", 0xb4b4b4, 0x000000]]) {
        const sample = drawn[state];
        assert.equal(sample.border, rgb(border), state + " left border");
        assert.equal(sample.bottom, rgb(border), state + " bottom border");
        assert.equal(sample.margin, 0, state + " resize margin is not drawn");
        assert.equal(sample.caption, 0xffffff, state + " caption background");
        for (const glyph of ["close", "maximize", "minimize"]) assert.equal(sample[glyph], rgb(text), `${state} ${glyph} glyph`);
        assert.ok(sample.title > 20, `${state} title text drawn (${sample.title} pixels)`);
    }
    writeFileSync(join(evidence, "frame.png"), Buffer.from(drawn.png.split(",")[1], "base64"));
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length, hitPoints: points }, null, 2) + "\n");
    console.log(`The non-client frame matched ${oracle.operations.length} Windows x86 operations (${points} hit-test points), ` +
        `and the browser-drawn frame followed its documented design, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
