// Writes Images.g.cs: the PNG and BMP files Stage 484 decodes (lane D2 of #329, decision 0146),
// each as a C# byte array with one kernel. Every image is drawn from formulas, and PNG data is
// compressed with Node's zlib at several levels and strategies, so the inflater sees stored,
// fixed-Huffman and dynamic-Huffman blocks. Run `node make-images.mjs` after changing this file;
// Images.g.cs is a committed build input.
import { deflateSync, constants } from "node:zlib";
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

// ------------------------------------------------------------------------------------ PNG
const crcTable = Array.from({ length: 256 }, (_, n) => {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    return c >>> 0;
});
function crc32(bytes) {
    let c = 0xffffffff;
    for (const b of bytes) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8);
    return (c ^ 0xffffffff) >>> 0;
}
function chunk(type, data) {
    const out = Buffer.alloc(12 + data.length);
    out.writeUInt32BE(data.length, 0);
    out.write(type, 4, "ascii");
    Buffer.from(data).copy(out, 8);
    out.writeUInt32BE(crc32(out.subarray(4, 8 + data.length)), 8 + data.length);
    return out;
}
const channelsOf = { 0: 1, 2: 3, 3: 1, 4: 2, 6: 4 };
// A sample value for channel c of pixel (x, y), at the given bit depth.
const sample = (x, y, c, depth, seed) => {
    const v = (x * 53 + y * 97 + c * 71 + seed * 29 + x * y * 13) & 0xffff;
    return depth === 16 ? (v * 0x9e37) & 0xffff : v & ((1 << depth) - 1);
};
// Raw (unfiltered) scanlines for a w x h image, packed at the bit depth.
function rawRows(w, h, colorType, depth, seed, alphaAt) {
    const channels = channelsOf[colorType];
    const rowBytes = Math.ceil(w * channels * depth / 8);
    return Array.from({ length: h }, (_, y) => {
        const row = Buffer.alloc(rowBytes);
        let bit = 0;
        for (let x = 0; x < w; x++) for (let c = 0; c < channels; c++) {
            let v = sample(x, y, c, depth, seed);
            // Alpha: a spread including 0 and full, so straight and premultiplied forms differ.
            if (alphaAt && c === channels - 1) v = alphaAt(x, y, depth);
            if (depth === 16) { row.writeUInt16BE(v, bit / 8); bit += 16; }
            else if (depth === 8) { row[bit / 8] = v; bit += 8; }
            else { row[bit >> 3] |= v << (8 - depth - (bit & 7)); bit += depth; }
        }
        return row;
    });
}
// The PNG filters: each row uses filter (y + offset) mod 5.
function filterRows(rows, bpp, offset) {
    const out = [];
    let previous = Buffer.alloc(rows[0]?.length ?? 0);
    rows.forEach((row, y) => {
        const type = (y + offset) % 5;
        const f = Buffer.alloc(row.length + 1);
        f[0] = type;
        for (let i = 0; i < row.length; i++) {
            const a = i >= bpp ? row[i - bpp] : 0, b = previous[i], c = i >= bpp ? previous[i - bpp] : 0;
            let predictor = 0;
            if (type === 1) predictor = a;
            else if (type === 2) predictor = b;
            else if (type === 3) predictor = (a + b) >> 1;
            else if (type === 4) {
                const p = a + b - c, pa = Math.abs(p - a), pb = Math.abs(p - b), pc = Math.abs(p - c);
                predictor = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
            }
            f[i + 1] = (row[i] - predictor) & 0xff;
        }
        out.push(f);
        previous = row;
    });
    return Buffer.concat(out);
}
// Adam7: the seven reduced images, each filtered on its own.
const adam7 = [[0, 0, 8, 8], [4, 0, 8, 8], [0, 4, 4, 8], [2, 0, 4, 4], [0, 2, 2, 4], [1, 0, 2, 2], [0, 1, 1, 2]];
function png({ w, h, colorType, depth, seed = 1, interlace = false, palette, trns, phys, gama, alphaAt,
    level = 6, strategy = constants.Z_DEFAULT_STRATEGY, idatParts = 1 }) {
    const channels = channelsOf[colorType];
    const bpp = Math.max(1, Math.ceil(channels * depth / 8));
    let data;
    if (!interlace) data = filterRows(rawRows(w, h, colorType, depth, seed, alphaAt), bpp, seed);
    else {
        // Draw the full image once, then pick each pass's pixels from it.
        const full = (x, y) => Array.from({ length: channels }, (_, c) =>
            alphaAt && c === channels - 1 ? alphaAt(x, y, depth) : sample(x, y, c, depth, seed));
        const parts = [];
        adam7.forEach(([x0, y0, dx, dy], pass) => {
            const pw = Math.ceil((w - x0) / dx), ph = Math.ceil((h - y0) / dy);
            if (pw <= 0 || ph <= 0) return;
            const rows = [];
            for (let py = 0; py < ph; py++) {
                const row = Buffer.alloc(Math.ceil(pw * channels * depth / 8));
                let bit = 0;
                for (let px = 0; px < pw; px++) for (const v of full(x0 + px * dx, y0 + py * dy)) {
                    if (depth === 16) { row.writeUInt16BE(v, bit / 8); bit += 16; }
                    else if (depth === 8) { row[bit / 8] = v; bit += 8; }
                    else { row[bit >> 3] |= v << (8 - depth - (bit & 7)); bit += depth; }
                }
                rows.push(row);
            }
            parts.push(filterRows(rows, bpp, pass));
        });
        data = Buffer.concat(parts);
    }
    const ihdr = Buffer.alloc(13);
    ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4);
    ihdr[8] = depth; ihdr[9] = colorType; ihdr[12] = interlace ? 1 : 0;
    const chunks = [chunk("IHDR", ihdr)];
    if (gama !== undefined) { const g = Buffer.alloc(4); g.writeUInt32BE(gama); chunks.push(chunk("gAMA", g)); }
    if (phys) {
        const p = Buffer.alloc(9);
        p.writeUInt32BE(phys[0], 0); p.writeUInt32BE(phys[1], 4); p[8] = phys[2] ?? 1;
        chunks.push(chunk("pHYs", p));
    }
    if (palette) chunks.push(chunk("PLTE", Buffer.from(palette.flatMap(c => [c >> 16 & 0xff, c >> 8 & 0xff, c & 0xff]))));
    if (trns) chunks.push(chunk("tRNS", Buffer.from(trns)));
    const z = deflateSync(data, { level, strategy });
    const step = Math.ceil(z.length / idatParts);
    for (let i = 0; i < z.length; i += step) chunks.push(chunk("IDAT", z.subarray(i, i + step)));
    chunks.push(chunk("IEND", Buffer.alloc(0)));
    return Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), ...chunks]);
}
const paletteOf = (n, seed) => Array.from({ length: n }, (_, i) => ((i * 77 + seed * 31) & 0xff) << 16 | ((i * 151 + 40) & 0xff) << 8 | ((i * 23 + seed * 89) & 0xff));
const spreadAlpha = (x, y, depth) => {
    const max = (1 << depth) - 1;
    const steps = [0, max, max >> 1, max >> 3, max - 1, 1];
    return steps[(x + 2 * y) % steps.length];
};

// ------------------------------------------------------------------------------------ BMP
// A BMP file: BITMAPFILEHEADER, an info header of `headerSize` bytes, optional masks and color
// table, then rows (bottom-up unless topDown) padded to 4 bytes.
function bmp({ w, h, bpp, seed = 1, colors = 0, compression = 0, masks, headerSize = 40, topDown = false, ppm = [3780, 3780], rle }) {
    const table = colors ? paletteOf(colors, seed) : [];
    const stride = Math.ceil(w * bpp / 32) * 4;
    let pixels;
    if (rle) pixels = rle;
    else {
        pixels = Buffer.alloc(stride * h);
        for (let y = 0; y < h; y++) {
            const row = (topDown ? y : h - 1 - y) * stride;
            for (let x = 0; x < w; x++) {
                const v = (x * 37 + y * 101 + seed * 13 + x * y * 7) >>> 0;
                if (bpp <= 8) pixels[row + (x * bpp >> 3)] |= (v % colors) << (8 - bpp - (x * bpp & 7));
                else if (bpp === 16) pixels.writeUInt16LE((v * 2654435761) >>> 16, row + 2 * x);
                else if (bpp === 24) { pixels[row + 3 * x] = v & 0xff; pixels[row + 3 * x + 1] = (v * 3) & 0xff; pixels[row + 3 * x + 2] = (v * 7) & 0xff; }
                else pixels.writeUInt32LE((Math.imul(v, 2654435761) >>> 0), row + 4 * x);
            }
        }
    }
    const maskBytes = masks && headerSize === 40 ? 12 : 0;
    const tableBytes = table.length * (headerSize === 12 ? 3 : 4);
    const offset = 14 + headerSize + maskBytes + tableBytes;
    const out = Buffer.alloc(offset + pixels.length);
    out.write("BM", 0, "ascii");
    out.writeUInt32LE(out.length, 2);
    out.writeUInt32LE(offset, 10);
    out.writeUInt32LE(headerSize, 14);
    if (headerSize === 12) {
        out.writeUInt16LE(w, 18); out.writeUInt16LE(h, 20); out.writeUInt16LE(1, 22); out.writeUInt16LE(bpp, 24);
    } else {
        out.writeInt32LE(w, 18); out.writeInt32LE(topDown ? -h : h, 22);
        out.writeUInt16LE(1, 26); out.writeUInt16LE(bpp, 28);
        out.writeUInt32LE(compression, 30); out.writeUInt32LE(pixels.length, 34);
        out.writeInt32LE(ppm[0], 38); out.writeInt32LE(ppm[1], 42);
        out.writeUInt32LE(colors, 46);
        if (masks) masks.forEach((m, i) => out.writeUInt32LE(m >>> 0, 54 + 4 * i));
    }
    let at = 14 + headerSize + maskBytes;
    for (const c of table) {
        out[at] = c & 0xff; out[at + 1] = c >> 8 & 0xff; out[at + 2] = c >> 16 & 0xff;
        at += headerSize === 12 ? 3 : 4;
    }
    pixels.copy(out, offset);
    return out;
}
// RLE8: runs, literals, an end of line and the end of bitmap; RLE4 likewise with nibble pairs.
const rle8 = Buffer.from([3, 1, 0, 4, 2, 3, 4, 5, 0, 0, 2, 7, 0, 3, 6, 5, 4, 0, 0, 0, 7, 2, 0, 0, 5, 1, 0, 1]);
const rle4 = Buffer.from([4, 0x12, 0, 3, 0x34, 0x50, 0, 0, 5, 0x67, 0, 0, 0, 4, 0x89, 0xab, 0, 0, 3, 0xcd, 0, 1]);

// ------------------------------------------------------------------------------------ cases
const cases = [
    ["PngRgba8", png({ w: 7, h: 5, colorType: 6, depth: 8, alphaAt: spreadAlpha })],
    ["PngRgb8", png({ w: 7, h: 5, colorType: 2, depth: 8, seed: 2 })],
    ["PngPalette8", png({ w: 7, h: 5, colorType: 3, depth: 8, palette: paletteOf(256, 3), seed: 3 })],
    ["PngPalette8Alpha", png({ w: 7, h: 5, colorType: 3, depth: 8, palette: paletteOf(200, 4), trns: [0, 255, 128, 7, 255, 1], seed: 4 })],
    ["PngPalette4", png({ w: 7, h: 5, colorType: 3, depth: 4, palette: paletteOf(16, 5), seed: 5 })],
    ["PngPalette2", png({ w: 7, h: 5, colorType: 3, depth: 2, palette: paletteOf(4, 6), seed: 6 })],
    ["PngPalette1", png({ w: 9, h: 5, colorType: 3, depth: 1, palette: [0x102030, 0xf0e0d0], seed: 7 })],
    ["PngPaletteShort", png({ w: 7, h: 5, colorType: 3, depth: 4, palette: paletteOf(9, 8), seed: 8 })],
    ["PngGray8", png({ w: 7, h: 5, colorType: 0, depth: 8, seed: 9 })],
    ["PngGray4", png({ w: 7, h: 5, colorType: 0, depth: 4, seed: 10 })],
    ["PngGray2", png({ w: 7, h: 5, colorType: 0, depth: 2, seed: 11 })],
    ["PngGray1", png({ w: 9, h: 5, colorType: 0, depth: 1, seed: 12 })],
    ["PngGray16", png({ w: 7, h: 5, colorType: 0, depth: 16, seed: 13 })],
    ["PngGray16Wide", png({ w: 64, h: 32, colorType: 0, depth: 16, seed: 27 })],
    ["PngGrayAlpha8", png({ w: 7, h: 5, colorType: 4, depth: 8, alphaAt: spreadAlpha, seed: 14 })],
    ["PngGrayAlpha16", png({ w: 7, h: 5, colorType: 4, depth: 16, alphaAt: spreadAlpha, seed: 15 })],
    ["PngRgb16", png({ w: 7, h: 5, colorType: 2, depth: 16, seed: 16 })],
    ["PngRgba16", png({ w: 7, h: 5, colorType: 6, depth: 16, alphaAt: spreadAlpha, seed: 17 })],
    ["PngRgbKey", png({ w: 7, h: 5, colorType: 2, depth: 8, seed: 18, trns: [0, 53 + 18 * 29 & 0xff, 0, (71 + 18 * 29) & 0xff, 0, (142 + 18 * 29) & 0xff] })],
    ["PngGrayKey", png({ w: 7, h: 5, colorType: 0, depth: 8, seed: 19, trns: [0, (19 * 29) & 0xff] })],
    ["PngAdam7Rgba8", png({ w: 11, h: 10, colorType: 6, depth: 8, interlace: true, alphaAt: spreadAlpha, seed: 20 })],
    ["PngAdam7Palette4", png({ w: 11, h: 10, colorType: 3, depth: 4, interlace: true, palette: paletteOf(16, 21), seed: 21 })],
    ["PngStored", png({ w: 7, h: 5, colorType: 6, depth: 8, alphaAt: spreadAlpha, level: 0, seed: 22 })],
    ["PngFixedHuffman", png({ w: 7, h: 5, colorType: 6, depth: 8, alphaAt: spreadAlpha, strategy: constants.Z_FIXED, seed: 23 })],
    ["PngLarge", png({ w: 61, h: 47, colorType: 2, depth: 8, level: 9, idatParts: 3, seed: 24 })],
    ["PngResolution", png({ w: 7, h: 5, colorType: 2, depth: 8, phys: [2835, 5669, 1], seed: 25 })],
    ["PngGamma", png({ w: 7, h: 5, colorType: 2, depth: 8, gama: 100000, seed: 26 })],
    ["Bmp1", bmp({ w: 9, h: 5, bpp: 1, colors: 2, seed: 1 })],
    ["Bmp4", bmp({ w: 7, h: 5, bpp: 4, colors: 16, seed: 2 })],
    ["Bmp8", bmp({ w: 7, h: 5, bpp: 8, colors: 256, seed: 3 })],
    ["Bmp8Short", bmp({ w: 7, h: 5, bpp: 8, colors: 12, seed: 4 })],
    ["Bmp16", bmp({ w: 7, h: 5, bpp: 16, seed: 5 })],
    ["Bmp16Bitfields565", bmp({ w: 7, h: 5, bpp: 16, compression: 3, masks: [0xf800, 0x07e0, 0x001f], seed: 6 })],
    ["Bmp24", bmp({ w: 7, h: 5, bpp: 24, seed: 7 })],
    ["Bmp24TopDown", bmp({ w: 7, h: 5, bpp: 24, topDown: true, seed: 8 })],
    ["Bmp32", bmp({ w: 7, h: 5, bpp: 32, seed: 9 })],
    ["Bmp32Bitfields", bmp({ w: 7, h: 5, bpp: 32, compression: 3, masks: [0x00ff0000, 0x0000ff00, 0x000000ff], seed: 10 })],
    ["Bmp32V5Alpha", bmp({ w: 7, h: 5, bpp: 32, compression: 3, headerSize: 124, masks: [0x00ff0000, 0x0000ff00, 0x000000ff, 0xff000000], seed: 11 })],
    ["Bmp24Resolution", bmp({ w: 7, h: 5, bpp: 24, ppm: [2835, 5669], seed: 12 })],
    ["BmpCore8", bmp({ w: 7, h: 5, bpp: 8, colors: 256, headerSize: 12, seed: 13 })],
    ["BmpRle8", bmp({ w: 7, h: 5, bpp: 8, colors: 16, compression: 1, rle: rle8, seed: 14 })],
    ["BmpRle4", bmp({ w: 7, h: 5, bpp: 4, colors: 16, compression: 2, rle: rle4, seed: 15 })]
];

const lines = [
    "// Generated by make-images.mjs (Stage 484, decision 0146). Do not edit.",
    "namespace GdiFixture",
    "{",
    "    public static unsafe partial class Kernels",
    "    {"
];
// Opaque 16-bit gray is decoded within 1 of Windows (decision 0146): those kernels return only the
// header hash, and the runner compares their records with a tolerance.
const tolerant = new Set(["PngGray16", "PngGray16Wide"]);
for (const [name, bytes] of cases) {
    lines.push(`        static readonly byte[] ${name}Bytes = { ${[...bytes].join(", ")} };`);
    lines.push(`        public static long Decode${name}() { return Decode(${name}Bytes, ${tolerant.has(name)}); }`);
}
lines.push("    }", "}", "");
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), "Images.g.cs"), lines.join("\n"));
console.log("Images.g.cs: " + cases.length + " images, " + cases.reduce((n, [, b]) => n + b.length, 0) + " bytes");
