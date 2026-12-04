// Stage 401 (#329, lane F). The native entries a browser launch can answer: registry keys
// ("user32!GetMessageW"). This builds the registry the same way
// stage-74-executable-entry/resource-host.mjs does for a launch that wants native imports (the
// `wantsNative` branch), from the same exported factories, and returns its keys. It runs in Node and
// creates no window, page or worker. Keep it in step with that branch when hosts are added there.
import { nativeKey, windowsClock, windowsScalars } from "../../scripts/native-imports.mjs";
import { createGdiHost } from "../stage-74-executable-entry/gdi-host.mjs";
import { createGdiPalettes } from "../stage-74-executable-entry/gdi-palettes.mjs";
import { createGdiplusCodecs } from "../stage-74-executable-entry/gdiplus-codecs.mjs";
import { createGdiplusFonts } from "../stage-74-executable-entry/gdiplus-fonts.mjs";
import { createGdiplusHost } from "../stage-74-executable-entry/gdiplus-host.mjs";
import { createGdiplusText } from "../stage-74-executable-entry/gdiplus-text.mjs";
import { createIconHost } from "../stage-74-executable-entry/icon-host.mjs";
import { createMemoryStreams } from "../stage-74-executable-entry/memory-streams.mjs";
import { monoLocaleEntry, monoLocaleModule } from "../stage-74-executable-entry/mono-locale-host.mjs";
import { createPlatformServices } from "../stage-74-executable-entry/platform-services.mjs";
import { createUser32Registry } from "../stage-74-executable-entry/user32-host.mjs";
import { createStreamHelpers } from "../stage-74-executable-entry/stream-helpers.mjs";
import { createUxThemeHost } from "../stage-74-executable-entry/uxtheme-host.mjs";
import { createWindowClassQueries } from "../stage-74-executable-entry/window-class-queries.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { win32ImportNames } from "../stage-74-executable-entry/win32-host.mjs";
import { createWindowsVersionHost } from "../stage-74-executable-entry/windows-version.mjs";

// Which browser host answers module!entry: "registry" (typed native imports, decision 0083),
// "win32" (the compiler's named standardwasm:win32 imports, matched by lower-camel entry name as
// win32-host.mjs lists them), "windows-version" (the CoreLib version leaf), "compiler" (an allocator the
// compiler lowers onto the module's native heap, decision 0138, so no host answers it), or null for none.
// Some entries reach a named import under another entry's name: the compiler binds SetClassLongPtrW to
// the SetClassLongW member (src/PortableCompiler/Win32ModuleBinding.cs), so x64 WinForms' close step is
// answered by setClassLongW (Stage 236 calls both names; Stage 522 records the close behaviour).
const namedImportAliases = new Map([["setClassLongPtrW", "setClassLongW"]]);
export function createServedBy() {
    const keys = registryKeys();
    const version = new Set(Object.keys(createWindowsVersionHost()));
    return (module, entry) => {
        const camel = entry.charAt(0).toLowerCase() + entry.slice(1);
        if (keys.has(module + "!" + entry)) return "registry";
        if (win32ImportNames.has(namedImportAliases.get(camel) ?? camel)) return "win32";
        if (version.has(camel)) return "windows-version";
        if (compilerHeapEntries.has(module + "!" + entry)) return "compiler";
        return null;
    };
}

// The factories and literal keys registryKeys() mirrors, and the factories in that branch that add no
// registry entries. checkMirror() fails when resource-host.mjs gains one that is in neither list.
export const mirrored = {
    factories: ["createPlatformServices", "createUser32Registry", "createGdiHost", "createGdiPalettes", "createIconHost",
        "createMemoryStreams", "createStreamHelpers", "createGdiplusHost", "createGdiplusCodecs", "createGdiplusFonts", "createGdiplusText", "createUxThemeHost", "createWindowClassQueries"],
    keys: ["qcall!NativeLibrary_GetSymbol", "kernel32!FreeLibrary"],
    unrelated: ["createWindowState", "createNativeSymbolLookup", "createPresenterSource", "createWindowManagerAdapter"]
};

export function checkMirror(resourceHostSource) {
    const start = resourceHostSource.indexOf("if (wantsNative) {");
    const end = resourceHostSource.indexOf("Object.assign(imports, nativeImports", start);
    if (start < 0 || end < 0) throw Error("Stage 401: resource-host.mjs no longer has the wantsNative registry branch registry-keys.mjs mirrors.");
    const branch = resourceHostSource.slice(start, end);
    const factories = new Set([...branch.matchAll(/\b(create[A-Z]\w*)\b/g)].map(match => match[1]));
    const unknown = [...factories].filter(name => !mirrored.factories.includes(name) && !mirrored.unrelated.includes(name));
    const keys = [...branch.matchAll(/"([a-z0-9_.]+![A-Za-z0-9_@]+)"/g)].map(match => match[1]).filter(key => !mirrored.keys.includes(key));
    if (unknown.length || keys.length)
        throw Error("Stage 401: registry-keys.mjs does not mirror resource-host.mjs: " + [...unknown, ...keys].join(", ") +
            ". Add them to registryKeys() and mirrored, or to mirrored.unrelated.");
}

// The entries src/PortableCompiler/NativeHeapImports.cs lowers (decision 0138). Keep in step with it.
// _aligned_malloc's alignment check traps there as ucrt's invalid-parameter fast-fail does on Windows x86
// (0xC0000409 for alignments 0, 3 and 24; lane E's probe on #329).
export const compilerHeapEntries = new Set(["ucrtbase!malloc", "ucrtbase!calloc", "ucrtbase!free", "ucrtbase!_aligned_malloc",
    "ucrtbase!_aligned_free", "ole32!CoTaskMemAlloc", "ole32!CoTaskMemFree", "kernel32!LocalAlloc", "kernel32!LocalFree",
    "oleaut32!SysAllocStringLen", "oleaut32!SysFreeString"]);

export function registryKeys() {
    const windows = createWindowState();
    const registry = { ...windowsScalars, ...windowsClock, ...createPlatformServices({ windows }),
        "qcall!NativeLibrary_GetSymbol": null, "kernel32!FreeLibrary": null };
    Object.assign(registry, createUser32Registry(windows));
    // Decision 0170: the class queries read win32-host's class state only when called.
    Object.assign(registry, createWindowClassQueries(windows));
    const gdi = createGdiHost({ extensions: [createGdiPalettes] });
    Object.assign(registry, gdi.registry);
    const icons = createIconHost({ gdi });
    Object.assign(registry, icons.registry);
    Object.assign(registry, createMemoryStreams().registry);
    // The stream helpers call back into the guest only when called, so no callbacks are needed here.
    Object.assign(registry, createStreamHelpers(undefined));
    Object.assign(registry, createGdiplusHost({ gdi, iconImage: icons.iconImage, extensions: [createGdiplusCodecs, createGdiplusFonts, createGdiplusText] }).registry);
    Object.assign(registry, createUxThemeHost({ gdi, appThemed: true, dpi: 96, windows }).registry);
    registry[nativeKey(monoLocaleModule, monoLocaleEntry)] = null;
    return new Set(Object.keys(registry));
}
