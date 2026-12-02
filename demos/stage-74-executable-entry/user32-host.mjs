import { createWindowGeometry } from "./window-geometry.mjs";
import { threadMessageQueue, writeMessage } from "./window-messages.mjs";
import { createDefaultWindowProcedure } from "./window-state.mjs";

// Stage 370 (#329 lane C, decision 0107): user32 entries reached through the typed native import
// table (decision 0083). The keys are "user32!<entry>". Each function receives the shared
// last-error state, whose memory is the module's memory 0, then the Wasm words. A user32 entry that
// is not listed here raises the CLR's EntryPointNotFoundException at the call, naming the DLL and
// the entry. It is never stubbed.

const keyDown = 0x0100, keyUp = 0x0101, character = 0x0102;
const systemKeyDown = 0x0104, systemKeyUp = 0x0105, systemCharacter = 0x0106;
const quitMessage = 0x0012, timerMessage = 0x0113;
const invalidWindow = 1400;
const broadcastWindow = 0xffff;
const messageBytes = 28;

// An address the registry dereferences. On Windows a bad MSG* is an access violation that ends
// the process, so it is a host Error here, which managed code cannot catch either.
function messageAddress(state, pointer) {
    const at = pointer >>> 0;
    if (!(state.memory instanceof WebAssembly.Memory))
        throw Error("StandardWasm: a user32 entry dereferences a MSG*, but the host lent no memory");
    if (at === 0 || at + messageBytes > state.memory.buffer.byteLength)
        throw Error("StandardWasm: access violation at native address " + at);
    return at;
}

function readMessage(state, pointer) {
    const view = new DataView(state.memory.buffer);
    const at = messageAddress(state, pointer);
    return { hwnd: view.getUint32(at, true), message: view.getUint32(at + 4, true),
        wParam: view.getUint32(at + 8, true), lParam: view.getInt32(at + 12, true) };
}

// The character TranslateMessage posts for a virtual key, or null when the key has none. The
// guest keyboard state has no modifier or toggle tracking yet, so letters are lower case, as on
// Windows with Shift and Caps Lock up. Keys whose character depends on the keyboard layout are a
// diagnostic, not a guess.
function translatedCharacter(virtualKey) {
    if (virtualKey >= 0x41 && virtualKey <= 0x5a) return virtualKey + 0x20;       // VK_A..VK_Z
    if (virtualKey >= 0x30 && virtualKey <= 0x39) return virtualKey;              // VK_0..VK_9
    if (virtualKey === 0x08 || virtualKey === 0x09 || virtualKey === 0x0d ||      // BACK, TAB, RETURN
        virtualKey === 0x1b || virtualKey === 0x20) return virtualKey;            // ESCAPE, SPACE
    if (virtualKey >= 0x60 && virtualKey <= 0x69) return virtualKey - 0x30;       // NUMPAD0..NUMPAD9
    if (virtualKey >= 0x6a && virtualKey <= 0x6f || virtualKey >= 0xba && virtualKey <= 0xe2)
        throw Error(`StandardWasm: user32!TranslateMessage has no keyboard layout for virtual key 0x${virtualKey.toString(16)}`);
    return null;
}

export function createUser32Registry(windows) {
    const queue = threadMessageQueue(windows);
    const validFilter = filter => filter === 0 || filter === 0xffffffff || windows.hasWindow(filter);

    function deliver(state, pointer, entry) {
        writeMessage(state.memory, messageAddress(state, pointer), entry);
        return entry.message === quitMessage && entry.hwnd === 0 ? 0 : 1;
    }

    function rejectFilter(state, pointer) {
        // The Windows oracle zeroes the MSG when the HWND filter is invalid.
        new Uint8Array(state.memory.buffer, messageAddress(state, pointer), messageBytes).fill(0);
        state.system = invalidWindow;
        return -1;
    }

    // GetMessageW is a JSPI suspending import (decision 0026). It returns synchronously when a
    // message is available. Otherwise it returns a Promise, which suspends the promising guest
    // entry until a post, a quit request or host input arrives, and the browser event loop keeps
    // running meanwhile. While suspended the host never calls into the module.
    function getMessageW(state, pointer, hwnd, minimum, maximum) {
        const filter = hwnd >>> 0, first = minimum >>> 0, last = maximum >>> 0;
        if (!validFilter(filter)) return rejectFilter(state, pointer);
        const entry = queue.take(filter, first, last, 0, true);
        if (entry) return deliver(state, pointer, entry);
        return (async () => {
            for (;;) {
                // Wake on a post, a quit request or host input, or when the next timer is due.
                const delay = queue.nextTimerDelay();
                let timeout;
                await Promise.race([queue.nextArrival(),
                    ...(delay === Infinity ? [] : [new Promise(resolve => { timeout = setTimeout(resolve, Math.ceil(delay)); })])]);
                clearTimeout(timeout);
                // A window can be destroyed while the guest waits for it.
                if (!validFilter(filter)) return rejectFilter(state, pointer);
                const next = queue.take(filter, first, last, 0, true);
                if (next) return deliver(state, pointer, next);
            }
        })();
    }
    getMessageW.suspending = true;

    const geometry = createWindowGeometry(windows);
    let creationDefaults;
    return {
        ...geometry.entries,
        // Geometry and destruction messages first, then the Stage 201 creation defaults, which
        // diagnose any other message.
        "user32!DefWindowProcW"(state, hwnd, message, wParam, lParam) {
            const handled = geometry.defaultGeometryMessage(state, hwnd >>> 0, message >>> 0, wParam >>> 0, lParam | 0);
            if (handled !== undefined) return handled;
            creationDefaults ??= createDefaultWindowProcedure(state.memory, windows);
            return creationDefaults(hwnd >>> 0, message >>> 0, wParam >>> 0, lParam | 0);
        },
        "user32!GetMessageW": getMessageW,
        "user32!TranslateMessage"(state, pointer) {
            const { hwnd, message, lParam, wParam } = readMessage(state, pointer);
            // The oracle returns 0 for a thread (null HWND) key message and posts nothing.
            if (hwnd === 0) return 0;
            if (message === keyUp || message === systemKeyUp) return 1;
            if (message !== keyDown && message !== systemKeyDown) return 0;
            const unit = translatedCharacter(wParam & 0xffff);
            // The character joins the tail of the posted queue, behind messages already there.
            if (unit !== null) queue.post(hwnd, message === keyDown ? character : systemCharacter, unit, lParam);
            return 1;
        },
        "user32!DispatchMessageW"(state, pointer) {
            const { hwnd, message, wParam, lParam } = readMessage(state, pointer);
            if (message === timerMessage && lParam !== 0)
                throw Error("StandardWasm: user32!DispatchMessageW does not yet call TIMERPROC callbacks");
            if (hwnd === 0) return 0;
            if (!windows.hasWindow(hwnd)) {
                state.system = invalidWindow;
                return 0;
            }
            return windows.dispatchWindowMessage(hwnd, message, wParam, lParam) | 0;
        },
        // A same-thread send calls the window procedure directly, so a procedure can send again
        // before it returns. The launch has one GUI thread and no other desktop windows.
        "user32!SendMessageW"(state, hwnd, message, wParam, lParam) {
            hwnd >>>= 0;
            if (hwnd === broadcastWindow)
                throw Error("StandardWasm: user32!SendMessageW to HWND_BROADCAST is not implemented by this host");
            if (!windows.hasWindow(hwnd)) {
                state.system = invalidWindow;
                return 0;
            }
            return windows.dispatchWindowMessage(hwnd, message >>> 0, wParam >>> 0, lParam | 0) | 0;
        },
        "user32!PostQuitMessage"(_state, code) {
            queue.quit(code);
        },
        // Stage 372. WinForms passes a null TIMERPROC and handles WM_TIMER in its window procedure.
        // A callback would need a retained decision 0098 token, so a non-null one is diagnosed.
        "user32!SetTimer"(state, hwnd, id, elapse, procedure) {
            if (procedure !== 0) throw Error("StandardWasm: user32!SetTimer with a TIMERPROC is not implemented by this host");
            hwnd >>>= 0;
            if (hwnd !== 0 && !windows.hasWindow(hwnd)) {
                state.system = invalidWindow;
                return 0;
            }
            const timer = queue.setTimer(hwnd, id, elapse);
            // The oracle returns 1 for a window timer with ID 0, otherwise the ID.
            return hwnd !== 0 && timer === 0 ? 1 : timer;
        },
        "user32!KillTimer"(state, hwnd, id) {
            hwnd >>>= 0;
            if (hwnd !== 0 && !windows.hasWindow(hwnd)) {
                state.system = invalidWindow;
                return 0;
            }
            // An unknown timer fails without changing the last error.
            return queue.killTimer(hwnd, id) ? 1 : 0;
        }
    };
}
