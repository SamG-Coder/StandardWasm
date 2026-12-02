// Writes IconResources.res, the Win32 resources linked into SystemIconFixture.dll (Stage 483 part
// B, #417). The icon and cursor images are drawn from formulas, so the fixture contains no
// third-party art. Run `node make-icon-resources.mjs` after changing this file; the .res is a
// committed build input.
//
// RT_ICON (3), every image LANG_NEUTRAL:
//   1 16x16 32-bpp alpha    2 32x32 32-bpp alpha    3 32x32 4-bpp    4 48x48 8-bpp
//   5 24x24 24-bpp          6 32x32 1-bpp           7 32x32 32-bpp red    8 32x32 32-bpp blue
// RT_GROUP_ICON (14):
//   1 (neutral) -> 1..6            "APPICON" (neutral) -> 2
//   20 en-US -> 7                  21 de-DE -> 8
//   22 de-DE -> 7, en-US -> 8      23 de-DE -> 7, fr-FR -> 8      24 neutral -> 7, en-US -> 8
//   40 -> 3, 41 -> 5, 42 -> 6 (one image each, neutral)
// RT_CURSOR (1): 9 32x32 1-bpp, hotspot (5, 7); 10 32x32 32-bpp alpha, hotspot (16, 2)
// RT_GROUP_CURSOR (12): 30 (neutral) -> 9, 10
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const RT_CURSOR = 1, RT_ICON = 3, RT_GROUP_CURSOR = 12, RT_GROUP_ICON = 14;
const neutral = 0, enUS = 0x409, deDE = 0x407, frFR = 0x40c;

// A deterministic pattern per image: channel values from x, y and a seed.
const pattern = (seed, x, y) => ({
    r: (x * 37 + y * 11 + seed * 53) & 0xff,
    g: (x * 13 + y * 29 + seed * 97) & 0xff,
    b: (x * 7 + y * 41 + seed * 17) & 0xff
});

// An icon or cursor image: a BITMAPINFOHEADER whose height is doubled, the color table, the XOR
// rows and then the AND rows, all bottom-up with 4-byte row alignment.
function image({ size, bpp, seed, alpha = false, solid, maskAt = (x, y) => (x + y) % 7 === 0 }) {
    const colors = bpp <= 8 ? 1 << bpp : 0;
    const xorStride = Math.ceil(size * bpp / 32) * 4, andStride = Math.ceil(size / 32) * 4;
    const bytes = new Uint8Array(40 + 4 * colors + (xorStride + andStride) * size);
    const view = new DataView(bytes.buffer);
    view.setUint32(0, 40, true);
    view.setInt32(4, size, true);
    view.setInt32(8, 2 * size, true);
    view.setUint16(12, 1, true);
    view.setUint16(14, bpp, true);
    view.setUint32(20, bytes.length - 40, true);
    for (let i = 0; i < colors; i++) {
        const { r, g, b } = pattern(seed, i, i * 3);
        view.setUint32(40 + 4 * i, bpp === 1 ? (i ? 0xffffff : 0) : (r << 16 | g << 8 | b), true);
    }
    const xorAt = 40 + 4 * colors, andAt = xorAt + xorStride * size;
    for (let y = 0; y < size; y++) {
        const row = xorAt + (size - 1 - y) * xorStride, andRow = andAt + (size - 1 - y) * andStride;
        for (let x = 0; x < size; x++) {
            const { r, g, b } = solid ?? pattern(seed, x, y);
            if (bpp === 32) {
                const a = alpha ? Math.floor(x * 255 / (size - 1)) : 0;
                view.setUint32(row + 4 * x, (a << 24 | r << 16 | g << 8 | b) >>> 0, true);
            } else if (bpp === 24) {
                bytes[row + 3 * x] = b; bytes[row + 3 * x + 1] = g; bytes[row + 3 * x + 2] = r;
            } else {
                const index = (x + 3 * y + seed) % colors, bit = x * bpp;
                bytes[row + (bit >> 3)] |= index << (8 - bpp - (bit & 7));
            }
            if (!alpha && maskAt(x, y)) bytes[andRow + (x >> 3)] |= 0x80 >> (x & 7);
        }
    }
    return bytes;
}
function cursor(hotspot, bytes) {
    const out = new Uint8Array(4 + bytes.length);
    const view = new DataView(out.buffer);
    view.setUint16(0, hotspot[0], true);
    view.setUint16(2, hotspot[1], true);
    out.set(bytes, 4);
    return out;
}

const icons = {
    1: { size: 16, bpp: 32, seed: 1, alpha: true },
    2: { size: 32, bpp: 32, seed: 2, alpha: true },
    3: { size: 32, bpp: 4, seed: 3 },
    4: { size: 48, bpp: 8, seed: 4 },
    5: { size: 24, bpp: 24, seed: 5 },
    6: { size: 32, bpp: 1, seed: 6 },
    7: { size: 32, bpp: 32, seed: 7, solid: { r: 0xc0, g: 0x10, b: 0x10 }, maskAt: () => false },
    8: { size: 32, bpp: 32, seed: 8, solid: { r: 0x10, g: 0x10, b: 0xc0 }, maskAt: () => false }
};
const cursors = {
    9: { hotspot: [5, 7], size: 32, bpp: 1, seed: 9 },
    10: { hotspot: [16, 2], size: 32, bpp: 32, seed: 10, alpha: true }
};

// A GRPICONDIR or CURSORDIR resource: a 6-byte header, then 14 bytes per entry ending in the
// image's resource id.
function group(isIcon, ids) {
    const bytes = new Uint8Array(6 + 14 * ids.length);
    const view = new DataView(bytes.buffer);
    view.setUint16(2, isIcon ? 1 : 2, true);
    view.setUint16(4, ids.length, true);
    ids.forEach((id, i) => {
        const at = 6 + 14 * i;
        const spec = isIcon ? icons[id] : cursors[id];
        if (isIcon) {
            bytes[at] = spec.size & 0xff;
            bytes[at + 1] = spec.size & 0xff;
            bytes[at + 2] = spec.bpp <= 8 ? (1 << spec.bpp) & 0xff : 0;
        } else {
            // A cursor entry stores a WORD width and a WORD height, the height doubled.
            view.setUint16(at, spec.size, true);
            view.setUint16(at + 2, 2 * spec.size, true);
        }
        view.setUint16(at + 4, 1, true);
        view.setUint16(at + 6, spec.bpp, true);
        view.setUint32(at + 8, image(spec).length + (isIcon ? 0 : 4), true);
        view.setUint16(at + 12, id, true);
    });
    return bytes;
}

// .res format: each entry is a RESOURCEHEADER { DataSize, HeaderSize, TYPE, NAME, DataVersion,
// MemoryFlags, LanguageId, Version, Characteristics } followed by its data, each DWORD-aligned.
// An empty 32-byte entry comes first and marks a 32-bit resource file.
const nameOrId = value => typeof value === "number" ? [0xffff, value] : [...value].map(c => c.charCodeAt(0)).concat(0);
function entry(type, name, language, data) {
    const words = [...nameOrId(type), ...nameOrId(name)];
    if (words.length % 2) words.push(0);
    const headerSize = 8 + 2 * words.length + 16;
    const out = new Uint8Array(headerSize + data.length + (4 - data.length % 4) % 4);
    const view = new DataView(out.buffer);
    view.setUint32(0, data.length, true);
    view.setUint32(4, headerSize, true);
    words.forEach((word, i) => view.setUint16(8 + 2 * i, word, true));
    const tail = 8 + 2 * words.length;
    view.setUint16(tail + 4, 0x1030, true);         // MOVEABLE | PURE | DISCARDABLE
    view.setUint16(tail + 6, language, true);
    out.set(data, headerSize);
    return out;
}

const empty = new Uint8Array(32);
new DataView(empty.buffer).setUint32(4, 32, true);
empty.set([0xff, 0xff, 0, 0, 0xff, 0xff, 0, 0], 8);
const entries = [empty];
for (const [id, spec] of Object.entries(icons)) entries.push(entry(RT_ICON, Number(id), neutral, image(spec)));
for (const [id, spec] of Object.entries(cursors)) entries.push(entry(RT_CURSOR, Number(id), neutral, cursor(spec.hotspot, image(spec))));
entries.push(entry(RT_GROUP_ICON, 1, neutral, group(true, [1, 2, 3, 4, 5, 6])));
entries.push(entry(RT_GROUP_ICON, "APPICON", neutral, group(true, [2])));
entries.push(entry(RT_GROUP_ICON, 20, enUS, group(true, [7])));
entries.push(entry(RT_GROUP_ICON, 21, deDE, group(true, [8])));
entries.push(entry(RT_GROUP_ICON, 22, deDE, group(true, [7])));
entries.push(entry(RT_GROUP_ICON, 22, enUS, group(true, [8])));
entries.push(entry(RT_GROUP_ICON, 23, deDE, group(true, [7])));
entries.push(entry(RT_GROUP_ICON, 23, frFR, group(true, [8])));
entries.push(entry(RT_GROUP_ICON, 24, neutral, group(true, [7])));
entries.push(entry(RT_GROUP_ICON, 24, enUS, group(true, [8])));
entries.push(entry(RT_GROUP_ICON, 40, neutral, group(true, [3])));
entries.push(entry(RT_GROUP_ICON, 41, neutral, group(true, [5])));
entries.push(entry(RT_GROUP_ICON, 42, neutral, group(true, [6])));
entries.push(entry(RT_GROUP_CURSOR, 30, neutral, group(false, [9, 10])));

const res = new Uint8Array(entries.reduce((sum, part) => sum + part.length, 0));
let offset = 0;
for (const part of entries) { res.set(part, offset); offset += part.length; }
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), "IconResources.res"), res);
console.log("IconResources.res: " + res.length + " bytes");
