import { readPe } from "../stage-73-executable-intake/loader/pe.mjs";

function pathKey(path) {
    return path.replaceAll("\\", "/").toLowerCase();
}

function findAsset(assets, declaredPath) {
    const key = pathKey(declaredPath);
    if (assets.has(key)) return assets.get(key);
    const file = key.split("/").at(-1);
    // The SDK can flatten package paths when publishing an apphost.
    const matches = [...assets].filter(([path]) => path.split("/").at(-1) === file);
    if (matches.length > 1) throw Error("Ambiguous managed companion: " + declaredPath);
    return matches[0]?.[1];
}

export function readManagedCompanions(selection, dependencies, runtimeTarget) {
    const target = dependencies.targets?.[runtimeTarget];
    if (!target || typeof target !== "object")
        throw Error("The dependency manifest does not contain the selected runtime target.");

    const companions = new Set();
    for (const library of Object.values(target)) {
        for (const path of Object.keys(library.runtime ?? {})) {
            if (!/\.(dll|exe)$/i.test(path)) continue;
            const asset = findAsset(selection.assets, path);
            if (!asset) throw Error("Add the original managed companion: " + path);
            if (asset === selection.entry) continue;
            validateManaged(asset, "Companion");
            companions.add(asset);
        }
    }
    for (const asset of selection.framework ?? []) {
        validateManaged(asset, "Framework asset");
        companions.add(asset);
    }
    return [...companions];
}

function validateManaged(asset, label) {
    if (!readPe(asset.bytes)?.managed)
        throw Error(label + " is not a managed .NET assembly: " + asset.path);
}

// The images of a packed bundle in owner order: the legacy format (repeated uint32 length and image) or decision 0059's
// module-origin format (a zero length, "SMO1", then length, basename byte length, image and UTF-16 basename).
export function unpackBundleImages(packed) {
    const view = new DataView(packed.buffer, packed.byteOffset, packed.byteLength);
    const origins = packed.length >= 8 && view.getUint32(0, true) === 0 && view.getUint32(4, true) === 0x314f4d53;
    const images = [];
    let cursor = origins ? 8 : 0;
    while (cursor < packed.length) {
        if (cursor + (origins ? 8 : 4) > packed.length) throw Error("StandardWasm: a truncated bundle header.");
        const size = view.getUint32(cursor, true), nameSize = origins ? view.getUint32(cursor + 4, true) : 0;
        cursor += origins ? 8 : 4;
        if (size === 0 || size > packed.length - cursor || nameSize > packed.length - cursor - size)
            throw Error("StandardWasm: a malformed bundle image range.");
        images.push(packed.subarray(cursor, cursor + size));
        cursor += size + nameSize;
    }
    return images;
}

export const hostAppContextDataExport ="\0setAppContextData";

// Decision 0232: the hostfxr AppContext properties of a launch, set through the module's "\0setAppContextData"
// before its entry point runs. The pair is built with the Main-argument builders that the export's String[]
// parameter makes the module export. A module built without the request has no export; nothing is set then, and
// AppContext.BaseDirectory keeps its own (located) fallback.
export function setHostAppContextData(exports, properties) {
    const set = exports[hostAppContextDataExport];
    if (typeof set !== "function") return false;
    const text = value => {
        const chars = exports["\0newString"](value.length);
        for (let i = 0; i < value.length; i++) exports["\0setStringCodeUnit"](chars, i, value.charCodeAt(i));
        return chars;
    };
    for (const [name, value] of Object.entries(properties)) {
        const pair = exports["\0newArguments"](2);
        exports["\0setArgument"](pair, 0, text(name));
        exports["\0setArgument"](pair, 1, text(value));
        set(pair);
    }
    return true;
}

// hostfxr's APP_CONTEXT_BASE_DIRECTORY: the entry assembly's folder with a trailing separator, under the launch
// directory (decision 0097's mount root).
export function appBaseDirectory(root, entryPath) {
    const folders = (entryPath ?? "").split(/[\\/]/).slice(0, -1).filter(Boolean);
    return [root, ...folders].join("\\") + "\\";
}

export function packEntry(owner, companions, entryRow, includeModuleOrigins = false, hostAppContextData = false) {
    const images = [owner, ...companions];
    const prefix = includeModuleOrigins ? 8 : 0;
    const header = includeModuleOrigins ? 8 : 4;
    const basenames = includeModuleOrigins ? images.map(asset => {
        if (asset.loadedFromBytes) return "";
        const name = asset.path.replaceAll("\\", "/").split("/").at(-1);
        if (!name || name === "." || name === ".." || /[:\0]/.test(name))
            throw Error("Expected a module basename.");
        return name;
    }) : [];
    const size = images.reduce((length, image, index) =>
        length + header + image.bytes.length + 2 * (basenames[index]?.length ?? 0), prefix);
    const bytes = new Uint8Array(size);
    const view = new DataView(bytes.buffer);
    if (includeModuleOrigins) view.setUint32(4, 0x314f4d53, true); // SMO1
    let cursor = prefix;
    for (let index = 0; index < images.length; index++) {
        const image = images[index].bytes;
        const name = basenames[index] ?? "";
        view.setUint32(cursor, image.length, true);
        if (includeModuleOrigins) view.setUint32(cursor + 4, name.length * 2, true);
        bytes.set(image, cursor + header);
        cursor += header + image.length;
        for (let unit = 0; unit < name.length; unit++) {
            view.setUint16(cursor, name.charCodeAt(unit), true);
            cursor += 2;
        }
    }
    const name = new TextEncoder().encode("run");
    // Decision 0232: a launch also asks for "\0setAppContextData" (row 0), the hostfxr AppContext properties.
    const request = hostAppContextData ? new TextEncoder().encode(hostAppContextDataExport) : new Uint8Array(0);
    const entries = new Uint8Array(8 + name.length + (request.length ? 8 + request.length : 0));
    const manifest = new DataView(entries.buffer);
    manifest.setUint32(0, entryRow, true);
    manifest.setUint32(4, name.length, true);
    entries.set(name, 8);
    if (request.length) {
        manifest.setUint32(8 + name.length + 4, request.length, true);
        entries.set(request, 8 + name.length + 8);
    }
    return [bytes, entries];
}
