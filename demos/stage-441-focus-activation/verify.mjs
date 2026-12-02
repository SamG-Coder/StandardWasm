import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 441 (#329 lane C3, decision 0127): activation and keyboard focus. Edge replays the Windows
// x86 oracle (recorded once with hidden windows at -32000: SetActiveWindow, SetFocus, EnableWindow,
// DestroyWindow of the active window and DefWindowProcW's activation defaults, with every message
// the windows receive), then a second launch checks the documented foreground behavior with real
// mouse input: click activation, SetForegroundWindow and the page losing and regaining focus.
const stage = join(root, "demos/stage-441-focus-activation");
const evidence = join(root, "artifacts/stage-441-focus-activation");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "FocusActivation", runtime);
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
    const names = ["ActivationError", "SetActivationError", "ReadWord", "DefaultActivation", "Activate", "ActiveWindow",
        "Focus", "FocusedWindow", "Foreground", "BringToForeground", "Enable", "Enabled", "Close", "RetrieveOne",
        "RetrievedWindow", "RetrievedMessage", "RetrievedWParam", "RetrievedLParam", "DispatchRetrieved"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    // SetActiveWindow, SetFocus and EnableWindow lower to their dedicated win32 bindings; both paths share window-state.mjs.
    for (const name of ["GetForegroundWindow", "SetForegroundWindow", "DestroyWindow"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return { results: await replay(), live: await live() };

    // Names an HWND word as the oracle does.
    function namer(handles, stale) {
        return hwnd => {
            hwnd |= 0;
            if (hwnd === 0) return "zero";
            const key = Object.keys(handles).find(name => handles[name] === hwnd) ?? Object.keys(stale).find(name => stale[name] === hwnd);
            return key ?? (hwnd > -100 && hwnd < 100 ? "hwnd:" + hwnd : "other");
        };
    }

    async function replay() {
        const windows = createWindowState();
        const log = [];
        const handles = {}, stale = {};
        const name = namer(handles, stale);
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            const word = offset => guest.ReadWord(lParam + offset);
            const detail = msg === 0x06 ? [wParam | 0, name(lParam)] : msg === 0x07 || msg === 0x08 ? [name(wParam), lParam | 0] :
                msg === 0x1c ? [wParam | 0, lParam === 0 ? "zero" : "thread"] : msg === 0x86 ? [wParam | 0, lParam === 0 ? "zero" : "handle"] :
                msg === 0x46 || msg === 0x47 ? [name(word(0)), name(word(4)), word(8), word(12), word(16), word(20), word(24)] :
                [wParam | 0, lParam | 0];
            log.push({ window: self, msg, detail });
            if (msg === 0x06 && self === "H") return 0;
            return guest.DefaultActivation(handles[self], msg, wParam, lParam);
        };
        const off = -32000;
        const layout = { A: [null, [off, off, 200, 150]], B: [null, [off, off, 100, 100]], C: ["A", [10, 10, 50, 50]],
            D: ["A", [70, 10, 50, 50]], E: ["C", [5, 5, 20, 20]], F: [null, [off, off, 300, 200]], G: [null, [off, off, 50, 50]],
            H: [null, [off, off, 60, 60]] };
        for (const [key, [parent, [x, y, width, height]]] of Object.entries(layout)) {
            const { style, extendedStyle } = oracle.initial[key];
            handles[key] = windows.register(style, procedure(key), { extendedStyle, parent: parent ? handles[parent] : 0 });
            windows.setWindowGeometry(handles[key], [x, y, x + width, y + height], [x, y, x + width, y + height]);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const handle = target => target === "zero" ? 0 : target === "invalid" ? -99 : handles[target] ?? stale[target];
        const results = [];
        for (const op of oracle.operations) {
            guest.SetActivationError(789);
            if (op.kind === "query") {
                results.push({ active: name(guest.ActiveWindow()), focus: name(guest.FocusedWindow()),
                    enabled: ["A", "C", "D"].map(key => guest.Enabled(handles[key])) });
                continue;
            }
            if (op.kind === "default") {
                const lParam = typeof op.lParam === "string" ? handle(op.lParam) : op.lParam;
                const result = guest.DefaultActivation(handles[op.target], op.msg, op.wParam, lParam) | 0;
                results.push({ result, error: guest.ActivationError(), log: log.splice(0) });
                continue;
            }
            const target = handle(op.target);
            const result = op.kind === "activate" ? name(guest.Activate(target)) : op.kind === "focus" ? name(guest.Focus(target)) :
                op.kind === "enable" ? String(guest.Enable(target, op.argument)) : String(guest.Close(target));
            const error = guest.ActivationError();
            if (op.kind === "destroy" && result === "1") {
                stale[op.target] = handles[op.target];
                delete handles[op.target];
            }
            results.push({ result, error, log: log.splice(0) });
        }
        return results;
    }

    // A second launch with two shown popups, P and Q, side by side, and P's child K. The page
    // element is the screen for real mouse input; the page's focus is the launch's foreground state.
    async function live() {
        const { attachMouseInput } = await import("/launch/mouse-input.mjs");
        const { attachActivation } = await import("/launch/window-activation.mjs");
        const windows = createWindowState();
        const handles = {};
        const log = [];
        const name = namer(handles, {});
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            const w = msg === 0x07 || msg === 0x08 || msg === 0x20 || msg === 0x21 ? name(wParam) : wParam | 0;
            const l = msg === 0x06 ? name(lParam) : msg === 0x1c ? (lParam === 0 ? "zero" : "thread") :
                msg === 0x86 ? (lParam === 0 ? "zero" : "handle") : msg === 0x46 || msg === 0x47 ? "pos" : lParam | 0;
            log.push(`${self} ${msg.toString(16)} ${msg === 0x46 || msg === 0x47 ? "pos" : w} ${l}`.replace(" pos pos", " pos"));
            return guest.DefaultActivation(handles[self], msg, wParam, lParam);
        };
        const layout = { P: [0x90000000, [0, 0, 300, 200], null], K: [0x50000000, [20, 20, 120, 80], "P"],
            Q: [0x90000000, [320, 0, 620, 200], null] };
        for (const [key, [style, rect, parent]] of Object.entries(layout)) {
            handles[key] = windows.register(style, procedure(key), { parent: parent ? handles[parent] : 0 });
            windows.setWindowGeometry(handles[key], rect, rect);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        document.body.style.margin = "0";
        const screen = document.createElement("div");
        screen.style.cssText = "position:absolute;left:0;top:0;width:640px;height:200px";
        document.body.append(screen);
        const errors = [];
        attachMouseInput(screen, windows, { onUnsupported: error => errors.push(String(error.message)) });
        attachActivation(globalThis, windows);
        globalThis.activationLive = {
            drain() {
                while (guest.RetrieveOne() !== 0) {
                    log.push(`get ${name(guest.RetrievedWindow())} ${(guest.RetrievedMessage() >>> 0).toString(16)} ` +
                        `${guest.RetrievedWParam() >>> 0} ${guest.RetrievedLParam() | 0}`);
                    guest.DispatchRetrieved();
                }
                return { log: log.splice(0), errors: errors.splice(0), active: name(guest.ActiveWindow()),
                    focus: name(guest.FocusedWindow()), foreground: name(guest.Foreground()) };
            },
            activate: key => name(guest.Activate(handles[key])),
            focus: key => name(guest.Focus(handles[key])),
            foreground: key => guest.BringToForeground(handles[key]),
            // Headless Edge has no OS window focus, so the page's blur and focus events are
            // dispatched to the window object the host listens on.
            pageFocus: focused => { globalThis.dispatchEvent(new FocusEvent(focused ? "focus" : "blur")); }
        };
        return true;
    }
}

// Windows raises the activated window after a window outside the recording process ("other" in
// the recording, the top window of another application). A launch has no other application's
// windows, so the host passes HWND_TOP; everything else in WINDOWPOS is compared as recorded.
const expectedOf = operation => {
    if (!operation.expected.log) return operation.expected;
    return { ...operation.expected, log: operation.expected.log.map(entry => entry.msg === 0x46 || entry.msg === 0x47
        ? { ...entry, detail: entry.detail.map((value, index) => index === 1 && value === "other" ? "zero" : value) } : entry) };
};

const pack = (x, y) => ((x & 0xffff) | (y << 16)) | 0;
const context = -1073741809; // ISC_SHOWUIALL
// The documented foreground sequences (decision 0127), in the recorded message order.
const focusMove = (from, to, notify) => [...(from ? [`${from} 8 ${to} 0`, `${from} 281 0 ${context}`] : []),
    `${to} 281 1 ${context}`, ...(notify ? [...(from ? [`${from} 282 1 0`] : []), `${to} 282 2 0`] : []), `${to} 7 ${from ?? "zero"} 0`];
const switchTo = (from, to, how) => [`${from} 86 0 handle`, `${from} 6 0 ${to}`, `${to} 46 pos`, `${to} 47 pos`,
    `${to} 86 1 handle`, `${to} 6 ${how} ${from}`];
const mouse = (window, message, wParam, client) => [`${window} 20 ${window} ${pack(1, message)}`,
    `get ${window} ${message.toString(16)} ${wParam} ${pack(...client)}`, `${window} ${message.toString(16)} ${wParam} ${pack(...client)}`];
const steps = [
    ["SetActiveWindow(P) with nothing active", live => live("activate", "P"), "zero", [
        "P 46 pos", "P 47 pos", "P 1c 1 thread", "Q 1c 1 thread", "P 86 1 zero", "P 6 1 zero", ...focusMove(null, "P", true)],
        { active: "P", focus: "P", foreground: "P" }],
    ["a click on Q activates it (WA_CLICKACTIVE)", (live, page) => page.mouse.click(450, 50), undefined, [
        `Q 84 0 ${pack(450, 50)}`, ...mouse("Q", 0x200, 0, [130, 50]),
        `Q 84 0 ${pack(450, 50)}`, `Q 21 Q ${pack(1, 0x201)}`, ...switchTo("P", "Q", 2), ...focusMove("P", "Q", true),
        ...mouse("Q", 0x201, 1, [130, 50]), `Q 84 0 ${pack(450, 50)}`, ...mouse("Q", 0x202, 0, [130, 50])],
        { active: "Q", focus: "Q", foreground: "Q" }],
    ["SetForegroundWindow(P)", live => live("foreground", "P"), 1, [...switchTo("Q", "P", 1), ...focusMove("Q", "P", true)],
        { active: "P", focus: "P", foreground: "P" }],
    ["SetFocus(K) inside P", live => live("focus", "K"), "P", focusMove("P", "K", false), { active: "P", focus: "K", foreground: "P" }],
    ["the page loses focus", live => live("pageFocus", false), undefined, [
        "P 86 0 zero", "P 6 0 zero", "P 1c 0 thread", "Q 1c 0 thread", "K 8 zero 0", `K 281 0 ${context}`, "K 282 1 0"],
        { active: "zero", focus: "zero", foreground: "zero" }],
    ["the page regains focus", live => live("pageFocus", true), undefined, [
        "P 46 pos", "P 1c 1 thread", "Q 1c 1 thread", "P 86 1 zero", "P 6 1 zero", ...focusMove(null, "P", true)],
        { active: "P", focus: "P", foreground: "P" }]
];

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage({ viewport: { width: 700, height: 300 } });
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
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], expectedOf(operation),
            `Windows parity for operation ${index} (${operation.kind} ${operation.target ?? ""} ${operation.msg ?? ""})`);

    const live = (call, ...args) => page.evaluate(({ call, args }) => globalThis.activationLive[call](...args), { call, args });
    let messages = 0;
    for (const [title, act, result, expected, state] of steps) {
        const returned = await act((call, ...args) => live(call, ...args), page);
        if (result !== undefined) assert.equal(returned, result, title + ": result");
        const { log, errors, ...now } = await live("drain");
        assert.deepEqual(errors, [], title);
        assert.deepEqual(log, expected, title);
        assert.deepEqual(now, state, title + ": active, focus and foreground");
        messages += log.length;
    }
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length, steps: steps.length, messages }, null, 2) + "\n");
    console.log(`Activation and focus matched ${oracle.operations.length} Windows x86 results, and ${steps.length} foreground ` +
        `sequences (${messages} messages) followed the documented rules, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
