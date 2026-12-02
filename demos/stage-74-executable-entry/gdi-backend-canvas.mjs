// The first GDI drawing backend: CPU pixel surfaces, with Canvas 2D for text and presentation
// (lane D, issue #330, decision 0116).
//
// gdi-host.mjs owns GDI semantics: handles, DC state, coordinate mapping, clipping and the exact
// pixel coverage of each primitive. A backend owns pixels. It receives device-space rectangles
// and pixel lists that are already clipped, plus a raster operation, and must apply them
// bit-exactly. GDI primitives are integer and non-antialiased, so the results are deterministic
// and compared with Windows at tolerance 0.
//
// Pixels use the Windows 32-bpp DIB layout: one little-endian uint32 per pixel, 0x00RRGGBB,
// rows top-down. GetDIBits and CreateBitmap copy them without conversion.
//
// The interface (decision 0116) is what a WebGPU backend (#313) must provide:
//   backend.createSurface(width, height)             -> surface
//   backend.measureAdvances(font, codeUnits)         -> fractional advance widths (text-host.mjs)
//   surface.width, surface.height
//   surface.fillRects(rects, pixel, rop2)            -- pen and brush fills subject to SetROP2
//   surface.patternBlt(rects, pixel, rop3)           -- PatBlt-style ROP3 with no source
//   surface.copyRects(rects, source, dx, dy, pixel, rop3)
//        -- destination (x, y) reads source (x - dx, y - dy); the source may be this surface,
//           and the result must be as if the source were read before any write
//   surface.plot(points, pixel, rop2)                -- flat [x0, y0, x1, y1, ...] device points
//   surface.read(x, y, width, height)                -> Uint32Array copy
//   surface.write(x, y, width, height, pixels)
// Rectangles are [left, top, right, bottom], exclusive, inside the surface. Raster operation
// codes are the Win32 values: rop2 is 1..16 (R2_*), rop3 is the dword's index byte (bits 16..23).

// Applies a binary raster operation: rop2 - 1 is a truth table indexed by (pen << 1) | dest.
export function rop2Function(rop2) {
    const table = (rop2 - 1) & 15;
    switch (table) {
        case 12: return pen => pen;                 // R2_COPYPEN
        case 10: return (pen, dest) => dest;        // R2_NOP
        case 6: return (pen, dest) => pen ^ dest;   // R2_XORPEN
        case 0: return () => 0;                     // R2_BLACK
        case 15: return () => 0xffffffff;           // R2_WHITE
    }
    return (pen, dest) => minterms(table, [pen, dest]);
}

// Applies a ternary raster operation: the index byte is a truth table indexed by
// (pattern << 2) | (source << 1) | dest.
export function rop3Function(index) {
    switch (index) {
        case 0xcc: return (pattern, source) => source;        // SRCCOPY
        case 0xf0: return pattern => pattern;                 // PATCOPY
        case 0xaa: return (pattern, source, dest) => dest;    // no-op
        case 0x00: return () => 0;                            // BLACKNESS
        case 0xff: return () => 0xffffffff;                   // WHITENESS
    }
    return (pattern, source, dest) => minterms(index, [pattern, source, dest]);
}

// Bitwise sum of the minterms whose truth-table bit is set, over 32-bit operands.
function minterms(table, operands) {
    const count = operands.length;
    let result = 0;
    for (let index = 0; index < 1 << count; index++) {
        if (((table >> index) & 1) === 0) continue;
        let term = 0xffffffff;
        for (let k = 0; k < count; k++) {
            const bit = (index >> (count - 1 - k)) & 1;
            term &= bit ? operands[k] : ~operands[k];
        }
        result |= term;
    }
    return result >>> 0;
}

export function createCpuSurface(width, height) {
    if (!Number.isInteger(width) || !Number.isInteger(height) || width < 0 || height < 0)
        throw new RangeError("A GDI surface needs integer, non-negative dimensions.");
    const pixels = new Uint32Array(width * height);
    const surface = {
        width, height, pixels,
        fillRects(rects, pixel, rop2) {
            const apply = rop2Function(rop2);
            for (const [left, top, right, bottom] of rects)
                for (let y = top; y < bottom; y++)
                    for (let x = left, at = y * width + left; x < right; x++, at++) pixels[at] = apply(pixel, pixels[at]);
        },
        patternBlt(rects, pixel, rop3) {
            const apply = rop3Function(rop3);
            for (const [left, top, right, bottom] of rects)
                for (let y = top; y < bottom; y++)
                    for (let x = left, at = y * width + left; x < right; x++, at++) pixels[at] = apply(pixel, 0, pixels[at]);
        },
        copyRects(rects, source, dx, dy, pixel, rop3) {
            const apply = rop3Function(rop3);
            for (const [left, top, right, bottom] of rects) {
                // Reading the whole source rectangle first gives memmove semantics within one surface.
                const block = source.read(left - dx, top - dy, right - left, bottom - top);
                for (let y = top, k = 0; y < bottom; y++)
                    for (let x = left, at = y * width + left; x < right; x++, at++, k++)
                        pixels[at] = apply(pixel, block[k], pixels[at]);
            }
        },
        plot(points, pixel, rop2) {
            const apply = rop2Function(rop2);
            for (let i = 0; i < points.length; i += 2) {
                const at = points[i + 1] * width + points[i];
                pixels[at] = apply(pixel, pixels[at]);
            }
        },
        read(x, y, w, h) {
            const out = new Uint32Array(w * h);
            for (let row = 0; row < h; row++) out.set(pixels.subarray((y + row) * width + x, (y + row) * width + x + w), row * w);
            return out;
        },
        write(x, y, w, h, data) {
            for (let row = 0; row < h; row++) pixels.set(data.subarray(row * w, row * w + w), (y + row) * width + x);
        }
    };
    return surface;
}

// Canvas 2D text measurement, used only where the Windows metrics snapshot has no entry.
function canvasMeasurer() {
    let context;
    return (font, codeUnits) => {
        if (!context) {
            if (typeof OffscreenCanvas !== "function")
                throw Error("StandardWasm GDI text measurement outside the metrics snapshot needs OffscreenCanvas.");
            context = new OffscreenCanvas(1, 1).getContext("2d");
        }
        const style = (font.italic ? "italic " : "") + font.weight + " ";
        context.font = style + Math.abs(font.emHeight) + "px \"" + font.face.replace(/["\\]/g, "") + "\"";
        return codeUnits.map(unit => context.measureText(String.fromCharCode(unit)).width);
    };
}

export function createCanvasBackend() {
    return { name: "canvas2d", createSurface: createCpuSurface, measureAdvances: canvasMeasurer() };
}
