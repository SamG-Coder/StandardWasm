// GDI+ grid-fitted glyphs and their placement (lane D of #329, decision 0230), for
// gdiplus-text.mjs's GdipDrawString.
//
// gdiplus-glyphs.json (tools/GdiPlusGlyphs) holds, per face, style and integer em size, each
// character's hinted advance (GDI's NONANTIALIASED_QUALITY width) and its SingleBitPerPixelGridFit
// ink as GDI+ draws it alone. The tool composed these at the positions fitLine computes and
// compared them with GDI+'s own rendering of test strings, at fractional origins and in both
// layouts; a font record with any mismatch was left out.
//
// Placement (measured, decision 0230). Grid-fitted GDI+ text sits at hinted advances, then is fitted
// to the ideal line width:
//   target = the ideal width (design advances x em / emHeight, tracked x1.03 outside the
//            typographic layout) truncated to 1/16 pixel and rounded half down;
//   excess = hinted width - target. When positive, the last glyph's advance gives up 1 pixel, then
//            the glyphs before it, from the end, 1 pixel each (spaces skipped).
// The model declines (fitLine returns null, a named error in the host) where it was not measured to
// hold: a shortfall of 12 pixels or more (GDI+ may widen the line), an excess of 2 or more with a
// space before the last glyph (GDI+ spreads it over spaces by a rule not yet modelled), and an
// excess of 2 or more outside the typographic layout.
// The snapshot's raw-deflate blobs are decoded with DecompressionStream at load (top-level await).

import snapshot from "./gdiplus-glyphs.json" with { type: "json" };

const decode = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));
async function inflate(base64) {
    if (typeof DecompressionStream !== "function")
        throw Error("StandardWasm GDI+ text drawing needs DecompressionStream to decode the Windows glyph snapshot.");
    const stream = new Blob([decode(base64)]).stream().pipeThrough(new DecompressionStream("deflate-raw"));
    return new Uint8Array(await new Response(stream).arrayBuffer());
}

const codePoints = [];
for (const [first, last] of snapshot.ranges) for (let code = first; code <= last; code++) codePoints.push(code);

// "face/style/em" -> { hinted: Map code -> advance, glyphs: Map code -> { left, top, width, height, ink } }
const records = new Map();
for (const font of snapshot.fonts) {
    const hintedBytes = decode(font.hinted), data = await inflate(font.mono);
    const hinted = new Map(), glyphs = new Map();
    let at = 0;
    codePoints.forEach((code, i) => {
        hinted.set(code, hintedBytes[i]);
        const left = data[at] << 24 >> 24, top = data[at + 1] << 24 >> 24, width = data[at + 2], height = data[at + 3];
        at += 4;
        glyphs.set(code, { left, top, width, height, ink: data.subarray(at, at + width * height) });
        at += width * height;
    });
    if (at !== data.length) throw Error("StandardWasm: gdiplus-glyphs.json record " + font.face + " " + font.em + " px is malformed");
    records.set(font.face + "/" + font.style + "/" + font.em, { hinted, glyphs });
}

// The captured record for a face, style (0..3) and integer em size, or undefined.
export const glyphRecord = (face, style, em) => records.get(face + "/" + style + "/" + em);

// Pen offsets (pixels from the first glyph) for `codes`, or null where the model declines.
// idealUnits[i] is the character's ideal advance in design units (tracked when not typographic).
export function fitLine(codes, record, idealUnits, em, emHeight, typographic) {
    const n = codes.length, advance = codes.map(code => record.hinted.get(code));
    let ideal = 0;
    for (const units of idealUnits) ideal += units * em / emHeight;
    const target = (Math.floor(16 * ideal) + 7) >> 4;
    let excess = advance.reduce((sum, value) => sum + value, 0) - target;
    const spaces = codes.slice(0, n - 1).filter(code => code === 0x20).length;
    if (-excess >= 12) return null;
    if (excess >= 2 && (spaces > 0 || !typographic)) return null;
    if (excess > 0) {
        advance[n - 1]--; excess--;
        for (let i = n - 2; excess > 0 && i >= 0; i--) { if (codes[i] === 0x20) continue; advance[i]--; excess--; }
    }
    const pen = [0];
    for (let i = 1; i < n; i++) pen.push(pen[i - 1] + advance[i - 1]);
    return pen;
}

// One coverage mask (0 or 256) for glyphs at pen offsets from device origin (x, y), in the shape
// gdiplus-raster.mjs's compositeMask takes. Glyph offsets are relative to the capture's origin.
export function lineMask(codes, record, pen, x, y) {
    let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
    codes.forEach((code, i) => {
        const glyph = record.glyphs.get(code);
        if (!glyph.width) return;
        left = Math.min(left, x + pen[i] + glyph.left); top = Math.min(top, y + glyph.top);
        right = Math.max(right, x + pen[i] + glyph.left + glyph.width); bottom = Math.max(bottom, y + glyph.top + glyph.height);
    });
    if (left === Infinity) return { left: 0, top: 0, width: 0, height: 0, coverage: new Uint16Array(0) };
    const width = right - left, height = bottom - top, coverage = new Uint16Array(width * height);
    codes.forEach((code, i) => {
        const glyph = record.glyphs.get(code);
        for (let gy = 0; gy < glyph.height; gy++)
            for (let gx = 0; gx < glyph.width; gx++)
                if (glyph.ink[gy * glyph.width + gx])
                    coverage[(y + glyph.top + gy - top) * width + x + pen[i] + glyph.left + gx - left] = 256;
    });
    return { left, top, width, height, coverage };
}
