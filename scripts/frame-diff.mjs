import { writeFileSync } from "node:fs";
import { deflateSync } from "node:zlib";

// #232 (lane C3b): comparing a launch's form frame with a recorded Windows frame, for winforms:traps' "ran" result.
// Pixels are 32-bpp DIB values (0x00RRGGBB with GDI's alpha byte), rows top-down, as GetDIBits and the host's window
// surfaces hold them. Like Stages 631 and 852, the comparison is exact: tolerance 0, alpha byte included.

// A recording's client area (Stage 631's frame hook format: { width, height, runs: [value, count, ...] }) as pixels.
export function expandRuns(client) {
    const pixels = new Uint32Array(client.width * client.height);
    let filled = 0;
    for (let i = 0; i < client.runs.length; i += 2) {
        const count = client.runs[i + 1];
        if (filled + count > pixels.length) throw Error("The recorded runs overflow a " + client.width + "x" + client.height + " frame.");
        pixels.fill(client.runs[i] >>> 0, filled, filled + count);
        filled += count;
    }
    if (filled !== pixels.length) throw Error("The recorded runs cover " + filled + " of " + pixels.length + " pixels.");
    return pixels;
}

// The launch's frame (launch.mjs captureClientArea: base64 of little-endian uint32 pixels).
export function decodeFrame(frame) {
    const bytes = Buffer.from(frame.pixels, "base64");
    if (bytes.length !== 4 * frame.width * frame.height) throw Error("The frame's pixel data does not match its size.");
    return new Uint32Array(bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.length));
}

// { differing, total, bounds: [left, top, right, bottom] of the differing pixels (exclusive) or null, first: { x, y,
// expected, actual } or null }. Frames of different sizes are not compared pixel by pixel.
export function compareFrames(expected, actual, width, height) {
    let differing = 0, first = null, left = width, top = height, right = 0, bottom = 0;
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            const at = y * width + x;
            if (expected[at] === actual[at]) continue;
            differing++;
            first ??= { x, y, expected: hex(expected[at]), actual: hex(actual[at]) };
            left = Math.min(left, x); top = Math.min(top, y); right = Math.max(right, x + 1); bottom = Math.max(bottom, y + 1);
        }
    }
    return { differing, total: width * height, bounds: differing ? [left, top, right, bottom] : null, first };
}

const hex = value => "0x" + (value >>> 0).toString(16).padStart(8, "0");

// A PNG of three panels side by side: the recorded frame, the launch's frame, and the difference (differing pixels
// red, equal ones a faded copy of the recording). Alpha is ignored for display; the comparison above includes it.
export function writeDiffPng(path, expected, actual, width, height) {
    writePanels(path, [expected, actual, null], width, height, expected, actual);
}

// A PNG of one frame (no recording to compare with).
export function writeFramePng(path, pixels, width, height) {
    writePanels(path, [pixels], width, height);
}

function writePanels(path, panels, width, height, expected, actual) {
    const gap = 4, panelWidth = width + gap, imageWidth = panels.length * width + (panels.length - 1) * gap;
    const raw = Buffer.alloc((imageWidth * 3 + 1) * height, 0xff);
    for (let y = 0; y < height; y++) {
        const row = y * (imageWidth * 3 + 1);
        raw[row] = 0; // filter: none
        for (let x = 0; x < width; x++) {
            const at = y * width + x;
            const put = (panel, value) => {
                const offset = row + 1 + (panel * panelWidth + x) * 3;
                raw[offset] = (value >>> 16) & 0xff; raw[offset + 1] = (value >>> 8) & 0xff; raw[offset + 2] = value & 0xff;
            };
            panels.forEach((pixels, panel) => {
                if (pixels) { put(panel, pixels[at]); return; }
                const same = expected[at] === actual[at];
                const faded = value => 0xc0 + (((value & 0xff) >> 2));
                put(panel, same ? (faded(expected[at] >>> 16) << 16) | (faded(expected[at] >>> 8) << 8) | faded(expected[at]) : 0xff0000);
            });
        }
    }
    const header = Buffer.alloc(13);
    header.writeUInt32BE(imageWidth, 0);
    header.writeUInt32BE(height, 4);
    header[8] = 8; header[9] = 2; // 8-bit RGB
    writeFileSync(path, Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
        chunk("IHDR", header), chunk("IDAT", deflateSync(raw)), chunk("IEND", Buffer.alloc(0))]));
}

const crcTable = Array.from({ length: 256 }, (_, n) => {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    return c >>> 0;
});

function chunk(type, data) {
    const out = Buffer.alloc(12 + data.length);
    out.writeUInt32BE(data.length, 0);
    out.write(type, 4, "ascii");
    data.copy(out, 8);
    let c = 0xffffffff;
    for (const byte of out.subarray(4, 8 + data.length)) c = crcTable[(c ^ byte) & 0xff] ^ (c >>> 8);
    out.writeUInt32BE((c ^ 0xffffffff) >>> 0, 8 + data.length);
    return out;
}
