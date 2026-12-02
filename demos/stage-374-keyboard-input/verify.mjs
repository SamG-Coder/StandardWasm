import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 374 (#329 lane C): keyboard state, the US layout and browser keyboard input. The Windows
// x86 oracle (recorded; one hidden popup, thread-local SetKeyboardState, no synthesized input)
// fixes MapVirtualKeyW, GetKeyState/GetKeyboardState and TranslateMessage under eight modifier
// states. Edge replays it, then types real keys into the page and checks the guest's messages.
const stage = join(root, "demos/stage-374-keyboard-input");
const evidence = join(root, "artifacts/stage-374-keyboard-input");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "KeyboardInput", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState, input) {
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
    const count = tool.CompileBundleDetailed(bundle, manifest(["SetKeys", "KeyState", "SnapshotKey", "MapKey",
        "SetSavedError", "SavedError", "SetCurrent", "Translate", "PeekCurrent", "CurrentMessage", "CurrentWParam",
        "CurrentLParam"]), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));

    const results = await replay(module, tool, oracle, instantiateManagedModule, createWindowState);
    return { results, input: input ? await input(module, tool, instantiateManagedModule, createWindowState) : null };

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const window = windows.register(0x80000000, () => 0);
        const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
        const results = [];
        for (const op of oracle.operations) {
            if (op.kind === "map") {
                const scan = guest.MapKey(op.key, 0) >>> 0;
                results.push({ scan, back: guest.MapKey(scan, 1) >>> 0, character: guest.MapKey(op.key, 2) >>> 0 });
            } else if (op.kind === "set-keys") {
                guest.SetSavedError(789);
                const result = guest.SetKeys(op.down, op.alsoDown, op.toggled);
                results.push({ result, error: guest.SavedError() });
            } else if (op.kind === "key-state") {
                results.push(op.expected.map(({ key }) => ({ key, state: guest.KeyState(key), snapshot: guest.SnapshotKey(key) })));
            } else if (op.kind === "translate") {
                guest.SetCurrent(window, op.message, op.key, op.lParam);
                const translated = guest.Translate();
                const posted = [];
                while (guest.PeekCurrent(0, 0, 0, 1) !== 0)
                    posted.push({ msg: guest.CurrentMessage() >>> 0, wParam: guest.CurrentWParam() >>> 0, lParam: guest.CurrentLParam() | 0 });
                results.push({ translated, posted });
            } else throw Error("Unknown operation " + op.kind);
        }
        return results;
    }
}

// Keystroke messages for browser input, built from Microsoft's documented lParam layout (repeat 1,
// scan code, extended bit 24, Alt context bit 29, previous state bit 30, transition bit 31) and the
// scan codes the Windows oracle recorded.
const scans = new Map(oracle.operations.filter(op => op.kind === "map").map(op => [op.key, op.expected.scan]));
const key = (message, vk, { extended = false, context = false, repeat = false } = {}) => {
    const up = message === 0x101 || message === 0x105;
    return { msg: message, wParam: vk, lParam: (1 | scans.get(vk) << 16 | (extended ? 1 << 24 : 0) | (context ? 1 << 29 : 0) |
        (up || repeat ? 1 << 30 : 0) | (up ? 1 << 31 : 0)) | 0 };
};
const char = (message, unit, vk, options) => ({ ...key(message, vk, options), msg: message, wParam: unit });
const expectedInput = [
    key(0x100, 0x10), key(0x100, 0x41), char(0x102, 0x41, 0x41), key(0x101, 0x41), key(0x101, 0x10),
    key(0x100, 0x25, { extended: true }), key(0x101, 0x25, { extended: true }),
    key(0x104, 0x12, { context: true }), key(0x104, 0x46, { context: true }), char(0x106, 0x66, 0x46, { context: true }),
    key(0x105, 0x46, { context: true }), key(0x105, 0x12),
    key(0x100, 0x14), key(0x101, 0x14), key(0x100, 0x42), char(0x102, 0x42, 0x42), key(0x101, 0x42),
    key(0x100, 0x14), key(0x101, 0x14),
    key(0x100, 0x41), char(0x102, 0x61, 0x41), key(0x100, 0x41, { repeat: true }), char(0x102, 0x61, 0x41, { repeat: true }),
    key(0x101, 0x41)
];

async function typeInto(page) {
    await page.keyboard.down("Shift");
    await page.keyboard.press("KeyA");
    await page.keyboard.up("Shift");
    await page.keyboard.press("ArrowLeft");
    await page.keyboard.down("Alt");
    await page.keyboard.press("KeyF");
    await page.keyboard.up("Alt");
    await page.keyboard.press("CapsLock");
    await page.keyboard.press("KeyB");
    await page.keyboard.press("CapsLock");
    await page.keyboard.down("KeyA");
    await page.keyboard.down("KeyA");
    await page.keyboard.up("KeyA");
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
        const exercise = (0, eval)("(" + source + ")");
        // A second launch receives real keyboard events through the page; the test drains it below.
        const input = async (module, tool, instantiate, createWindows) => {
            const { attachKeyboardInput } = await import("/launch/keyboard-input.mjs");
            const windows = createWindows();
            const window = windows.register(0x80000000, () => 0);
            const { exports: guest } = await instantiate(module, tool, [], {}, "Fixture.exe", windows);
            windows.setFocus(window, error => { throw Error("SetFocus failed " + error); });
            const surface = document.createElement("div");
            surface.tabIndex = 0;
            document.body.append(surface);
            surface.focus();
            const errors = [];
            attachKeyboardInput(surface, windows, error => errors.push(String(error.message)));
            globalThis.drainKeyboard = () => {
                const messages = [];
                while (guest.PeekCurrent(0, 0, 0, 1) !== 0) {
                    const message = { msg: guest.CurrentMessage() >>> 0, wParam: guest.CurrentWParam() >>> 0,
                        lParam: guest.CurrentLParam() | 0 };
                    messages.push(message);
                    if (message.msg === 0x100 || message.msg === 0x104) guest.Translate();
                }
                return { messages, errors };
            };
            return true;
        };
        return exercise(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState, input);
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected,
            `Windows parity for ${operation.kind} ${operation.state ?? ""} ${operation.key ?? ""}`);
    // Each keydown is translated as the pump would, so characters follow their keys. A posted
    // character joins the tail, so drain after every key group to keep the order of a live pump.
    await typeInto(page);
    const typed = await page.evaluate(() => globalThis.drainKeyboard());
    assert.deepEqual(typed.errors, []);
    assert.deepEqual(typed.messages, expectedInput, "browser keystrokes as Windows keystroke messages");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, layout: oracle.layout, edge: browser.version(), operations: oracle.operations.length,
        keystrokes: typed.messages.length }, null, 2) + "\n");
    console.log(`Keyboard state and US translation matched ${oracle.operations.length} Windows x86 results, and ` +
        `${typed.messages.length} keystroke messages from real browser input, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
