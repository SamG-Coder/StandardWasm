import assert from "node:assert/strict";
import { createGlobalizationRegistry, signatures } from "./globalization-host.mjs";

// Decision 0123: the marshalling contract of globalization-host.mjs, checked against a stand-in
// sidecar with lane B's createIcuSidecar shape. The stand-in has its own memory and grows it on
// allocation, so stale buffer views would show up. ICU's answers themselves are compared with Windows
// by the ICU stage once the real sidecar is built; this file checks only what the registry moves.
const key = name => "system.globalization.native!GlobalizationNative_" + name;

function standIn() {
    const memory = new WebAssembly.Memory({ initial: 1, maximum: 64 });
    let next = 64;
    const live = new Set();
    const units = (pointer, count) => Array.from({ length: count }, (_, i) => new DataView(memory.buffer).getUint16(pointer + 2 * i, true));
    const text = pointer => {
        let s = "";
        for (let at = pointer; ; at += 2) {
            const unit = new DataView(memory.buffer).getUint16(at, true);
            if (!unit) return s;
            s += String.fromCharCode(unit);
        }
    };
    const functions = {
        GlobalizationNative_LoadICU: () => 1,
        // ChangeCase(src, srcLength, dst, dstLength, toUpper)
        GlobalizationNative_ChangeCase: (src, length, dst, capacity, upper) => {
            const view = new DataView(memory.buffer);
            units(src, length).forEach((unit, i) => {
                const c = String.fromCharCode(unit);
                view.setUint16(dst + 2 * i, (upper ? c.toUpperCase() : c.toLowerCase()).charCodeAt(0), true);
            });
        },
        // GetSortHandle(utf8 locale, IntPtr* handle) -> ResultCode 0
        GlobalizationNative_GetSortHandle: (locale, output) => {
            const bytes = new Uint8Array(memory.buffer);
            let name = "";
            for (let at = locale; bytes[at]; at++) name += String.fromCharCode(bytes[at]);
            new DataView(memory.buffer).setUint32(output, name === "en-US" ? 0x5000 : 0x6000, true);
            return 0;
        },
        GlobalizationNative_CloseSortHandle: () => undefined,
        // CompareString(handle, a, aLength, b, bLength, options)
        GlobalizationNative_CompareString: (handle, a, aLength, b, bLength) => {
            const left = String.fromCharCode(...units(a, aLength)), right = String.fromCharCode(...units(b, bLength));
            return left < right ? -1 : left > right ? 1 : 0;
        },
        // GetLocaleInfoInt(locale, type, int* value)
        GlobalizationNative_GetLocaleInfoInt: (locale, type, output) => {
            new DataView(memory.buffer).setInt32(output, text(locale).length * 1000 + type, true);
            return 1;
        },
        // GetLocaleName(locale, value, capacity): grows the sidecar memory before writing.
        GlobalizationNative_GetLocaleName: (locale, output, capacity) => {
            memory.grow(1);
            const name = text(locale) + "!";
            const view = new DataView(memory.buffer);
            for (let i = 0; i < capacity; i++) view.setUint16(output + 2 * i, i < name.length ? name.charCodeAt(i) : 0, true);
            return 1;
        },
    };
    return {
        memory,
        version: 0x4a000000,
        live,
        alloc(bytes) {
            const pointer = next;
            next += (bytes + 7) & ~7;
            if (next > memory.buffer.byteLength) memory.grow(1);
            live.add(pointer);
            return pointer;
        },
        free(pointer) { live.delete(pointer); },
        call(name, ...words) {
            if (!functions[name]) throw new TypeError("not exported: " + name);
            return functions[name](...words);
        },
    };
}

const guestMemory = new WebAssembly.Memory({ initial: 1 });
const state = { system: 0, pinvoke: 0, memory: guestMemory };
const guest = new DataView(guestMemory.buffer);
const writeWide = (address, text) => {
    for (let i = 0; i < text.length; i++) guest.setUint16(address + 2 * i, text.charCodeAt(i), true);
    guest.setUint16(address + 2 * text.length, 0, true);
};
const readWide = (address, count) => String.fromCharCode(...Array.from({ length: count }, (_, i) => guest.getUint16(address + 2 * i, true)));

// No sidecar: no entries, so the library is absent and calls are the CLR's DllNotFoundException.
assert.deepEqual(createGlobalizationRegistry(), {});

const sidecar = standIn();
const registry = createGlobalizationRegistry({ icu: sidecar });
assert.equal(registry[key("LoadICU")](state), 1);
assert.equal(registry[key("GetICUVersion")](state), 0x4a000000);
// Every reached entry is registered.
for (const name of Object.keys(signatures)) assert.equal(typeof registry[key(name)], "function", name);

// Counted UTF-16 in, counted UTF-16 out.
writeWide(256, "MiXeD");
registry[key("ChangeCase")](state, 256, 5, 512, 5, 1);
assert.equal(readWide(512, 5), "MIXED");

// NUL-terminated UTF-8 in, handle out, then the handle is accepted and closed.
new Uint8Array(guestMemory.buffer).set(new TextEncoder().encode("en-US\0"), 1024);
assert.equal(registry[key("GetSortHandle")](state, 1024, 1100), 0);
const handle = guest.getUint32(1100, true);
assert.equal(handle, 0x5000);
writeWide(1200, "apple");
writeWide(1300, "banana");
assert.equal(registry[key("CompareString")](state, handle, 1200, 5, 1300, 6, 0), -1);
assert.throws(() => registry[key("CompareString")](state, 0x5004, 1200, 5, 1300, 6, 0), /did not issue/);
registry[key("CloseSortHandle")](state, handle);
assert.throws(() => registry[key("CompareString")](state, handle, 1200, 5, 1300, 6, 0), /did not issue/);

// NUL-terminated UTF-16 in, int* out.
writeWide(1400, "en-US");
assert.equal(registry[key("GetLocaleInfoInt")](state, 1400, 7, 1500), 1);
assert.equal(guest.getInt32(1500, true), 5007);

// The sidecar grows its memory during the call; the output is read from the current buffer.
writeWide(1600, "fr");
registry[key("GetLocaleName")](state, 1600, 1700, 4);
assert.equal(readWide(1700, 4), "fr!\0");

// Every loan is returned, and guest pointers are bounds-checked.
assert.equal(sidecar.live.size, 0);
assert.throws(() => registry[key("ChangeCase")](state, 65530, 5, 512, 5, 1), /access violation/);
assert.equal(sidecar.live.size, 0);
// The callback and application-local entries are diagnosed.
assert.throws(() => registry[key("EnumCalendarInfo")](state, 0, 1400, 1, 1, 0), /not modelled/);
assert.throws(() => registry[key("InitICUFunctions")](state, 0, 0, 0, 0), /not modelled/);
// A sidecar entry it does not export is the sidecar's TypeError, never a silent 0.
assert.throws(() => registry[key("ToAscii")](state, 0, 256, 1, 512, 1), TypeError);
console.log("globalization-host marshalling checks passed against a stand-in sidecar.");
