// The shared ICU sidecar's interface (icu-sidecar.mjs, decision 0123), exercised against the real
// sidecar and the stock icudt.dat. Lane E's CoreCLR registry relies on these properties; the
// culture-data comparison with the x86 CLR belongs to its own stage.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { createIcuSidecar } from "../stage-74-executable-entry/icu-sidecar.mjs";

export function checkIcuSidecar(sidecarBytes, icuData) {
    const module = new WebAssembly.Module(sidecarBytes);
    const exported = new Set(WebAssembly.Module.exports(module).map(entry => entry.name));
    const listed = readFileSync(join(import.meta.dirname, "icu-exports.txt"), "utf8").split(/\r?\n/)
        .map(line => line.trim()).filter(line => line && !line.startsWith("#"));
    for (const name of listed) assert.ok(exported.has(name), "sidecar export " + name);

    const icu = createIcuSidecar(module, new Uint8Array(icuData));
    // GetICUVersion packs major.minor.patch.build into bytes; the stock pack ships ICU 7x.
    assert.ok(icu.version >>> 24 >= 68, "ICU major version " + (icu.version >>> 24));
    assert.equal(icu.call("GlobalizationNative_LoadICU"), 1);
    assert.throws(() => icu.call("GlobalizationNative_IanaIdToWindowsId", 0, 0, 0), TypeError);
    assert.throws(() => icu.call("malloc", 4), TypeError);
    assert.throws(() => icu.call("GlobalizationNative_LoadICU", 1), TypeError);

    const putUtf16 = text => {
        const pointer = icu.alloc(2 * text.length + 2);
        const view = new DataView(icu.memory.buffer);
        for (let index = 0; index < text.length; index++) view.setUint16(pointer + 2 * index, text.charCodeAt(index), true);
        view.setUint16(pointer + 2 * text.length, 0, true);
        return pointer;
    };
    const getUtf16 = (pointer, units) => {
        const view = new DataView(icu.memory.buffer);
        let text = "";
        for (let index = 0; index < units; index++) {
            const unit = view.getUint16(pointer + 2 * index, true);
            if (unit === 0) break;
            text += String.fromCharCode(unit);
        }
        return text;
    };

    // Invariant casing of a counted buffer.
    const source = putUtf16("Istanbul ß");
    const upper = icu.alloc(64);
    icu.call("GlobalizationNative_ChangeCaseInvariant", source, 10, upper, 10, 1);
    assert.equal(getUtf16(upper, 10), "ISTANBUL ß");

    // Locale canonicalization and membership.
    const name = putUtf16("en-us");
    const canonical = icu.alloc(2 * 157);
    assert.equal(icu.call("GlobalizationNative_GetLocaleName", name, canonical, 157), 1);
    assert.equal(getUtf16(canonical, 157), "en-US");
    assert.equal(icu.call("GlobalizationNative_IsPredefinedLocale", name), 1);

    // Linguistic comparison through a sort handle the sidecar issued (GetSortHandle takes UTF-8).
    const utf8 = icu.alloc(6);
    new Uint8Array(icu.memory.buffer, utf8, 6).set([0x65, 0x6e, 0x2d, 0x55, 0x53, 0]);
    const handleOut = icu.alloc(4);
    assert.equal(icu.call("GlobalizationNative_GetSortHandle", utf8, handleOut), 0);
    const handle = new DataView(icu.memory.buffer).getUint32(handleOut, true);
    const left = putUtf16("apple"), right = putUtf16("Banana");
    assert.ok(icu.call("GlobalizationNative_CompareString", handle, left, 5, right, 6, 0) < 0);
    assert.ok(icu.call("GlobalizationNative_CompareString", handle, right, 6, left, 5, 0) > 0);
    // IgnoreCase (1) makes these equal.
    const lower = putUtf16("banana");
    assert.equal(icu.call("GlobalizationNative_CompareString", handle, lower, 6, right, 6, 1), 0);
    icu.call("GlobalizationNative_CloseSortHandle", handle);

    // Growth: a large allocation may replace the buffer; the getter returns the live one.
    const before = icu.memory.buffer.byteLength;
    const large = icu.alloc(before);
    assert.ok(large && icu.memory.buffer.byteLength > before);
    assert.equal(getUtf16(canonical, 157), "en-US");
    for (const pointer of [source, upper, name, canonical, utf8, handleOut, left, right, lower, large]) icu.free(pointer);

    return { version: [24, 16, 8, 0].map(shift => (icu.version >>> shift) & 0xff).join("."),
        exports: listed.length, memoryBytes: icu.memory.buffer.byteLength };
}
