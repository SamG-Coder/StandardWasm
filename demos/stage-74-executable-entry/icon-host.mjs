// user32's icons and created cursors for the browser host (lane D2 of #329, decision 0139).
//
// createIconHost returns a decision 0083 registry for the icon entries the Stage 117 census reaches
// (CreateIconFromResourceEx, GetIconInfo, DrawIconEx, CopyImage, DestroyIcon, DestroyCursor) and
// iconImage(handle) for GDI+ (GdipCreateBitmapFromHICON). System cursors (LoadCursorW(NULL, IDC_*))
// belong to window-cursor.mjs (lane C3, decision 0126); they are shared, so destroying one
// succeeds and changes nothing, as on Windows.
//
// Measured on Windows 11 x86 (Stage 480/481, into memory DCs only):
// - CreateIconFromResourceEx takes an icon image: a BITMAPINFOHEADER whose height covers the XOR
//   and AND bitmaps, the color table for 1/4/8 bpp, the XOR rows, then the 1-bpp AND rows, all
//   bottom-up with 4-byte row alignment. A cursor image starts with its hotspot (two WORDs).
//   Icons get their hotspot at (width / 2, height / 2).
// - A 32-bpp image with any nonzero alpha is an alpha icon. DrawIconEx(DI_NORMAL) premultiplies
//   each pixel as floor(c * a / 255) and AlphaBlends it (gdi-host's composite), ignoring the mask.
// - Every other icon draws its mask with SRCAND, then its colors with SRCINVERT. DI_MASK and
//   DI_IMAGE alone copy (SRCCOPY) the mask (0 black, 1 white) or the color bits, alpha byte
//   included. Stretching in DrawIconEx is nearest-neighbor.
// - GetIconInfo reports a 1-bpp mask of the icon's size and a 32-bpp color bitmap holding the
//   XOR pixels as stored (alpha byte included; 0 for images under 32 bpp).
// - Destroying an icon twice fails with ERROR_INVALID_CURSOR_HANDLE (1402).
// Not implemented, each a host error naming the entry: PNG-compressed images, resampling at
// creation (CreateIconFromResourceEx with a size other than the image's, which Windows smooths),
// and LR_* load flags.

import { systemCursorHandle } from "./window-cursor.mjs";
import systemIconSnapshot from "./system-icons.json" with { type: "json" };

const invalidCursorHandle = 1402, invalidParameter = 87, resourceTypeNotFound = 1813;
const LR_LOADFROMFILE = 0x0010, LR_SHARED = 0x8000;

// The shared system icons (IDI_APPLICATION..IDI_SHIELD, 32512..32518) as Windows 11 returns them
// from LoadIconW(NULL, id): 32x32, 32-bpp, plus the resource frames DrawIconEx uses at 16, 24 and
// 48 pixels, captured by tools/SystemIconSnapshot (Stage 483).
const decodeBase64 = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));
function systemIconImage(id) {
    const entry = systemIconSnapshot.icons[String(id)];
    if (!entry) return undefined;
    const icon = decodeSnapshotImage(entry.image);
    icon.shared = true;
    icon.frames = new Map(Object.entries(entry.frames).map(([size, frame]) => [Number(size), decodeSnapshotImage(frame)]));
    return icon;
}
function decodeSnapshotImage(entry) {
    const bytes = decodeBase64(entry.pixels), rows = decodeBase64(entry.mask);
    const view = new DataView(bytes.buffer);
    const pixels = Uint32Array.from({ length: entry.width * entry.height }, (_, i) => view.getUint32(4 * i, true));
    const mask = Uint8Array.from({ length: entry.width * entry.height }, (_, i) => {
        const x = i % entry.width, y = Math.floor(i / entry.width);
        return (rows[y * entry.maskWidthBytes + (x >> 3)] >> (7 - (x & 7))) & 1;
    });
    return { width: entry.width, height: entry.height, pixels, mask, alpha: pixels.some(p => p >>> 24 !== 0), isIcon: true,
        hotspot: entry.hotspot };
}
const DI_MASK = 1, DI_IMAGE = 2, DI_DEFAULTSIZE = 8;
const SRCCOPY = 0x00cc0020, SRCAND = 0x008800c6, SRCINVERT = 0x00660046;
const IMAGE_BITMAP = 0, IMAGE_ICON = 1, IMAGE_CURSOR = 2;
const LR_COPYDELETEORG = 0x0008;
// SM_CXICON / SM_CXCURSOR at 96 DPI, for DI_DEFAULTSIZE.
const defaultIconSize = 32;

export function createIconHost({ gdi, systemMetric = () => defaultIconSize } = {}) {
    const icons = new Map();
    let next = 1;
    // User handles: an index in the low word and a uniqueness word, clear of lane C3's
    // 0x10000 + IDC_* system cursor handles.
    const mint = icon => {
        const handle = (0x00a10000 + 4 * next++) >>> 0;
        icons.set(handle, icon);
        return handle;
    };
    const isSystemCursor = handle => {
        const id = (handle >>> 0) - 0x10000;
        return id > 0 && systemCursorHandle(id) === (handle >>> 0);
    };

    function view(state, entry, address, length) {
        if (!(state.memory instanceof WebAssembly.Memory))
            throw Error("StandardWasm user32!" + entry + " dereferences a pointer, but the host set no state.memory");
        const start = address >>> 0;
        if (start === 0 || start + length > state.memory.buffer.byteLength)
            throw Error("StandardWasm: access violation at native address " + start + " in user32!" + entry);
        return new DataView(state.memory.buffer, start, length);
    }

    // Decodes an icon or cursor image into { width, height, pixels (0xAARRGGBB as stored), mask
    // (one byte per pixel, 1 = AND bit set), alpha, hotspot }.
    function decodeImage(entry, data, isIcon) {
        let at = 0;
        let hotspot = null;
        if (!isIcon) { hotspot = [data.getUint16(0, true), data.getUint16(2, true)]; at = 4; }
        if (data.byteLength >= at + 8 && data.getUint32(at, true) === 0x474e5089)
            throw Error("StandardWasm user32!" + entry + ": PNG-compressed icon images are not implemented");
        const headerSize = data.getUint32(at, true);
        if (headerSize < 40) throw Error("StandardWasm user32!" + entry + ": icon images with a " + headerSize + "-byte BITMAPCOREHEADER are not implemented");
        const width = data.getInt32(at + 4, true), doubled = data.getInt32(at + 8, true);
        const bpp = data.getUint16(at + 14, true), compression = data.getUint32(at + 16, true);
        if (compression !== 0) throw Error("StandardWasm user32!" + entry + ": compressed icon bitmaps (" + compression + ") are not implemented");
        if (![1, 4, 8, 24, 32].includes(bpp)) throw Error("StandardWasm user32!" + entry + ": " + bpp + "-bpp icon images are not implemented");
        const height = Math.abs(doubled) / 2;
        if (!(width > 0 && height > 0)) return null;
        const used = data.getUint32(at + 32, true);
        const colors = bpp <= 8 ? (used || 1 << bpp) : 0;
        const table = Array.from({ length: colors }, (_, i) => data.getUint32(at + headerSize + 4 * i, true) & 0xffffff);
        const xorStride = Math.ceil(width * bpp / 32) * 4, andStride = Math.ceil(width / 32) * 4;
        const xorAt = at + headerSize + 4 * colors, andAt = xorAt + xorStride * height;
        if (andAt + andStride * height > data.byteLength) throw Error("StandardWasm user32!" + entry + ": the icon image is shorter than its header describes");
        const pixels = new Uint32Array(width * height), mask = new Uint8Array(width * height);
        for (let y = 0; y < height; y++) {
            const row = xorAt + (height - 1 - y) * xorStride, andRow = andAt + (height - 1 - y) * andStride;
            for (let x = 0; x < width; x++) {
                let value;
                if (bpp === 32) value = data.getUint32(row + 4 * x, true);
                else if (bpp === 24) value = (data.getUint8(row + 3 * x) | data.getUint8(row + 3 * x + 1) << 8 | data.getUint8(row + 3 * x + 2) << 16) >>> 0;
                else {
                    const bit = x * bpp, byte = data.getUint8(row + (bit >> 3));
                    value = table[(byte >> (8 - bpp - (bit & 7))) & ((1 << bpp) - 1)] ?? 0;
                }
                pixels[y * width + x] = value >>> 0;
                mask[y * width + x] = (data.getUint8(andRow + (x >> 3)) >> (7 - (x & 7))) & 1;
            }
        }
        const alpha = bpp === 32 && pixels.some(p => p >>> 24 !== 0);
        return { width, height, pixels, mask, alpha, isIcon, hotspot: hotspot ?? [width >> 1, height >> 1] };
    }

    // Temporary 32-bpp GDI bitmaps for an icon's mask and colors, selected into memory DCs.
    function withSourceDCs(state, icon, body) {
        const reg = gdi.registry;
        const maskPixels = Uint32Array.from(icon.mask, bit => bit ? 0x00ffffff : 0);
        const made = [gdi.createBitmapFromPixels(icon.width, icon.height, maskPixels),
            gdi.createBitmapFromPixels(icon.width, icon.height, icon.pixels)];
        const dcs = made.map(bitmap => {
            const dc = reg["gdi32!CreateCompatibleDC"](state, 0);
            return { dc, previous: reg["gdi32!SelectObject"](state, dc, bitmap) };
        });
        try { return body(dcs[0].dc, dcs[1].dc); }
        finally {
            dcs.forEach(({ dc, previous }, i) => {
                reg["gdi32!SelectObject"](state, dc, previous);
                reg["gdi32!DeleteDC"](state, dc);
                reg["gdi32!DeleteObject"](state, made[i]);
            });
        }
    }

    function drawIcon(state, hdc, x, y, icon, width, height, flags) {
        const reg = gdi.registry;
        const blit = (source, rop) => width === icon.width && height === icon.height
            ? reg["gdi32!BitBlt"](state, hdc, x, y, width, height, source, 0, 0, rop)
            : reg["gdi32!StretchBlt"](state, hdc, x, y, width, height, source, 0, 0, icon.width, icon.height, rop);
        const mode = flags & (DI_MASK | DI_IMAGE);
        if (mode === (DI_MASK | DI_IMAGE) && icon.alpha) {
            // Nearest-neighbor stretch, then floor(c * a / 255) premultiplication and AlphaBlend.
            const ok = gdi.composite(hdc, "user32!DrawIconEx", [x, y, x + width, y + height], null, (dx, dy) => {
                const p = icon.pixels[Math.floor(dy * icon.height / height) * icon.width + Math.floor(dx * icon.width / width)];
                const a = p >>> 24;
                if (a === 0) return null;
                const pre = shift => Math.floor((p >>> shift & 0xff) * a / 255);
                return ((a << 24) | (pre(16) << 16) | (pre(8) << 8) | pre(0)) >>> 0;
            });
            return ok ? 1 : 0;
        }
        return withSourceDCs(state, icon, (maskDC, colorDC) => {
            if (mode === DI_MASK) return blit(maskDC, SRCCOPY);
            if (mode === DI_IMAGE) return blit(colorDC, SRCCOPY);
            return blit(maskDC, SRCAND) && blit(colorDC, SRCINVERT) ? 1 : 0;
        });
    }

    const user = {
        CreateIconFromResourceEx(state, bits, size, isIcon, version, cx, cy, flags) {
            if ((bits >>> 0) === 0 || size <= 0) { state.system = invalidParameter; return 0; }
            if (version !== 0x00030000) throw Error("StandardWasm user32!CreateIconFromResourceEx: format version 0x" + (version >>> 0).toString(16) + " is not implemented");
            if (flags & ~0x40) throw Error("StandardWasm user32!CreateIconFromResourceEx: load flags 0x" + (flags >>> 0).toString(16) + " are not implemented");
            const icon = decodeImage("CreateIconFromResourceEx", view(state, "CreateIconFromResourceEx", bits, size), isIcon !== 0);
            if (!icon) { state.system = invalidParameter; return 0; }
            const wantedWidth = cx || (flags & 0x40 ? systemMetric(isIcon ? 11 : 13) : icon.width);
            const wantedHeight = cy || (flags & 0x40 ? systemMetric(isIcon ? 12 : 14) : icon.height);
            if (wantedWidth !== icon.width || wantedHeight !== icon.height)
                throw Error("StandardWasm user32!CreateIconFromResourceEx: resampling a " + icon.width + "x" + icon.height +
                    " image to " + wantedWidth + "x" + wantedHeight + " is not implemented");
            return mint(icon);
        },
        GetIconInfo(state, handle, info) {
            const icon = icons.get(handle >>> 0);
            if (!icon) { state.system = invalidCursorHandle; return 0; }
            if (typeof gdi.createMonochromeBitmap !== "function")
                throw Error("StandardWasm user32!GetIconInfo: the 1-bpp mask bitmap needs lane D's gdi.createMonochromeBitmap");
            const rows = Math.ceil(icon.width / 16) * 2;
            const bits = new Uint8Array(rows * icon.height);
            icon.mask.forEach((bit, i) => { if (bit) bits[Math.floor(i / icon.width) * rows + ((i % icon.width) >> 3)] |= 0x80 >> (i % icon.width & 7); });
            const mask = gdi.createMonochromeBitmap(icon.width, icon.height, bits);
            const color = gdi.createBitmapFromPixels(icon.width, icon.height, icon.pixels);
            const out = view(state, "GetIconInfo", info, 20);
            out.setInt32(0, icon.isIcon ? 1 : 0, true);
            out.setUint32(4, icon.hotspot[0], true);
            out.setUint32(8, icon.hotspot[1], true);
            out.setUint32(12, mask, true);
            out.setUint32(16, color, true);
            return 1;
        },
        DrawIconEx(state, hdc, x, y, handle, cx, cy, step, flickerBrush, flags) {
            const icon = icons.get(handle >>> 0);
            if (!icon) {
                if (isSystemCursor(handle)) throw Error("StandardWasm user32!DrawIconEx: drawing system cursors is not implemented");
                state.system = invalidCursorHandle;
                return 0;
            }
            if ((flickerBrush >>> 0) !== 0) throw Error("StandardWasm user32!DrawIconEx: flicker-free drawing through a brush is not implemented");
            if (step !== 0) throw Error("StandardWasm user32!DrawIconEx: animated cursor steps are not implemented");
            if ((flags & (DI_MASK | DI_IMAGE)) === 0) return 1;
            const width = cx || (flags & DI_DEFAULTSIZE ? systemMetric(11) : icon.width);
            const height = cy || (flags & DI_DEFAULTSIZE ? systemMetric(12) : icon.height);
            // A system icon keeps its resource: at another size DrawIconEx draws that size's own
            // frame (measured at 16 pixels, Stage 483) rather than stretching the 32-pixel image.
            if (icon.frames && (width !== icon.width || height !== icon.height)) {
                const frame = width === height ? icon.frames.get(width) : undefined;
                if (!frame) throw Error("StandardWasm user32!DrawIconEx: drawing a system icon at " + width + "x" + height +
                    " (Windows resamples its resource frames) is not implemented");
                return drawIcon(state, hdc, x, y, frame, width, height, flags);
            }
            return drawIcon(state, hdc, x, y, icon, width, height, flags);
        },
        CopyImage(state, handle, type, cx, cy, flags) {
            if (type === IMAGE_BITMAP) throw Error("StandardWasm user32!CopyImage: IMAGE_BITMAP is not implemented");
            if (type !== IMAGE_ICON && type !== IMAGE_CURSOR) { state.system = invalidParameter; return 0; }
            const icon = icons.get(handle >>> 0);
            if (!icon) {
                if (isSystemCursor(handle)) throw Error("StandardWasm user32!CopyImage: copying system cursors is not implemented");
                state.system = invalidCursorHandle;
                return 0;
            }
            if ((cx && cx !== icon.width) || (cy && cy !== icon.height))
                throw Error("StandardWasm user32!CopyImage: resampling icons is not implemented");
            if (flags & ~LR_COPYDELETEORG) throw Error("StandardWasm user32!CopyImage: flags 0x" + (flags >>> 0).toString(16) + " are not implemented");
            const copy = mint({ ...icon, shared: false, frames: undefined, pixels: icon.pixels.slice(), mask: icon.mask.slice() });
            if ((flags & LR_COPYDELETEORG) && !icon.shared) icons.delete(handle >>> 0);
            return copy;
        },
        // System icons (decision 0139 addendum, Stage 483). LoadIconW(NULL, IDI_*) returns one
        // shared 32x32 icon per id; an unknown id or a string name fails with
        // ERROR_RESOURCE_TYPE_NOT_FOUND. LoadImageW(NULL, ...) returns the same shared icon,
        // whatever size is asked, but only with LR_SHARED.
        LoadIconW(state, instance, name) {
            if ((instance >>> 0) !== 0)
                throw Error("StandardWasm user32!LoadIconW: icon resources of a module are not implemented (#417 part B)");
            return sharedSystemIcon(state, name);
        },
        LoadImageW(state, instance, name, type, cx, cy, flags) {
            if (type !== IMAGE_ICON) throw Error("StandardWasm user32!LoadImageW: image type " + type + " is not implemented");
            if (flags & LR_LOADFROMFILE) throw Error("StandardWasm user32!LoadImageW: LR_LOADFROMFILE is not implemented");
            if ((instance >>> 0) !== 0)
                throw Error("StandardWasm user32!LoadImageW: icon resources of a module are not implemented (#417 part B)");
            if (!(flags & LR_SHARED)) { state.system = resourceTypeNotFound; return 0; }
            return sharedSystemIcon(state, name);
        },
        // Picks an RT_ICON id from an RT_GROUP_ICON directory (GRPICONDIR) as Windows does,
        // fitted to every Stage 483 probe:
        //   - The target size is cx x cy. Zero means SM_CXICON/SM_CYICON (32) with LR_DEFAULTSIZE,
        //     and the first entry's size without it.
        //   - Size cost per axis: larger entries cost their excess, smaller ones twice their
        //     shortfall. The lowest total wins; ties keep the earlier entry.
        //   - Among entries with that cost, LR_MONOCHROME takes the lowest bit depth; otherwise
        //     the highest depth up to 32. A zero wBitCount means log2(bColorCount), or 8 with no
        //     color count.
        LookupIconIdFromDirectoryEx(state, directory, isIcon, cx, cy, flags) {
            return lookupIconId(state, "LookupIconIdFromDirectoryEx", directory, isIcon, cx, cy, flags);
        },
        LookupIconIdFromDirectory(state, directory, isIcon) {
            return lookupIconId(state, "LookupIconIdFromDirectory", directory, isIcon, 0, 0, 0);
        },
        DestroyIcon(state, handle) { return destroy(state, handle); },
        DestroyCursor(state, handle) { return destroy(state, handle); }
    };

    function lookupIconId(state, entry, directory, isIcon, cx, cy, flags) {
        if (!isIcon) throw Error("StandardWasm user32!" + entry + ": cursor directories (RT_GROUP_CURSOR) are not implemented");
        const header = view(state, entry, directory, 6);
        const count = header.getUint16(4, true);
        if (header.getUint16(2, true) !== 1 || count === 0) { state.system = invalidParameter; return 0; }
        const data = view(state, entry, directory, 6 + 14 * count);
        const entries = Array.from({ length: count }, (_, i) => {
            const at = 6 + 14 * i;
            const width = data.getUint8(at) || 256, height = data.getUint8(at + 1) || 256, colors = data.getUint8(at + 2);
            const bits = data.getUint16(at + 6, true) || (colors ? Math.ceil(Math.log2(colors)) : 8);
            return { width, height, bits, id: data.getUint16(at + 12, true) };
        });
        const targetWidth = cx || (flags & 0x40 ? systemMetric(11) : entries[0].width);
        const targetHeight = cy || (flags & 0x40 ? systemMetric(12) : entries[0].height);
        const cost = (size, target) => size < target ? 2 * (target - size) : size - target;
        const sizeCost = e => cost(e.width, targetWidth) + cost(e.height, targetHeight);
        const best = Math.min(...entries.map(sizeCost));
        let pick = null, pickCost = Infinity;
        for (const e of entries) {
            if (sizeCost(e) !== best) continue;
            const colorCost = flags & 1 ? e.bits : e.bits <= 32 ? 32 - e.bits : 1000 + e.bits;
            if (colorCost < pickCost) { pick = e; pickCost = colorCost; }
        }
        return pick.id;
    }

    const systemIcons = new Map();
    function sharedSystemIcon(state, name) {
        const id = name >>> 0;
        let handle = systemIcons.get(id);
        if (!handle) {
            const image = id <= 0xffff ? systemIconImage(id) : undefined;
            if (!image) { state.system = resourceTypeNotFound; return 0; }
            handle = mint(image);
            systemIcons.set(id, handle);
        }
        return handle;
    }

    function destroy(state, handle) {
        // Shared icons are never destroyed; the call still succeeds.
        if (icons.get(handle >>> 0)?.shared) return 1;
        if (icons.delete(handle >>> 0)) return 1;
        // Shared system cursors are never destroyed; the call still succeeds.
        if (isSystemCursor(handle)) return 1;
        state.system = invalidCursorHandle;
        return 0;
    }

    const registry = Object.create(null);
    for (const [name, entry] of Object.entries(user)) registry["user32!" + name] = entry;
    return {
        registry,
        // { width, height, pixels (0xAARRGGBB as stored), mask (1 = AND bit), alpha, isIcon, hotspot }
        // for a created icon or cursor, or undefined.
        iconImage: handle => icons.get(handle >>> 0)
    };
}
