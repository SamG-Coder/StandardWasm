import { appBaseDirectory, packEntry, readManagedCompanions, setHostAppContextData, unpackBundleImages } from "./companions.mjs";
import { registerDesktopKernel32 } from "./desktop-kernel32.mjs";
import { registerDesktopSystemModules } from "./desktop-system-modules.mjs";
import { frameworkInventory, frameworkMissingExitCode, frameworkMissingMessage, resolveFrameworks } from "./frameworks.mjs";
import { validName } from "./long-path-host.mjs";
import { instantiateManagedModule } from "./resource-host.mjs";
import { foldWin32Name } from "./win32-upcase.mjs";

const decoder = new TextDecoder("utf-8", { fatal: true });
// Stage 198: the virtual directory that holds the dropped executable.
export const virtualExecutableDirectory = "C:\\StandardWasm\\App";

// Issue #275: the launch directory as Win32 path APIs see it. The mount lists
// exactly the files the user dropped, at their publish-relative paths. Files
// extracted from a single-file bundle and supplied framework assets are not on
// disk beside a Windows apphost, so they are left out. The virtual volume has no
// 8.3 names, as on a volume with short-name creation disabled. The running
// executable and entry assembly are mapped images, so deleting them is refused.
//
// #232: the mount is rooted at the executable directory's parent (C:\StandardWasm), holding the executable
// directory (App) and an empty, writable Temp beside it, which GetTempPath names (desktop-kernel32.mjs). Windows'
// %TEMP% is likewise outside the application's directory; EnableVisualStyles writes its theming manifest there.
export function launchFileSystem(selection, directory = virtualExecutableDirectory) {
    const split = directory.lastIndexOf("\\");
    const root = directory.slice(0, split), leaf = directory.slice(split + 1);
    const entries = [{ path: leaf, kind: "directory" }], kinds = new Map([[foldWin32Name(leaf), "directory"]]);
    if (foldWin32Name(leaf) !== foldWin32Name("Temp")) {
        entries.push({ path: "Temp", kind: "directory" });
        kinds.set(foldWin32Name("Temp"), "directory");
    }
    const inUse = new Set([selection.executablePath, selection.entry?.path].filter(Boolean));
    for (const asset of selection.assets?.values?.() ?? []) {
        if (asset.loadedFromBytes || typeof asset.path !== "string") continue;
        const relative = asset.path.replaceAll("\\", "/").split("/");
        // Windows cannot hold a name the mount rejects, so it is not on the volume.
        if (!relative.every(validName)) continue;
        const names = [leaf, ...relative];
        const keys = names.map((_, depth) => names.slice(0, depth + 1).map(foldWin32Name).join("/"));
        // A file and a folder cannot share one name in a directory; the first dropped one wins.
        if (kinds.has(keys.at(-1)) || keys.slice(0, -1).some(key => kinds.get(key) === "file")) continue;
        keys.forEach((key, depth) => {
            const kind = depth === keys.length - 1 ? "file" : "directory";
            if (kinds.has(key)) return;
            kinds.set(key, kind);
            entries.push({ path: names.slice(0, depth + 1).join("/"), kind,
                ...(kind === "file" && inUse.has(asset.path) ? { readOnly: true } : {}) });
        });
    }
    return { currentDirectory: directory, longPathMount: { root, entries }, tempDirectory: root + "\\Temp\\" };
}

function readManifest(asset) {
    if (!asset) throw Error("Provide the original .NET deployment manifests.");
    return JSON.parse(decoder.decode(asset.bytes));
}

export async function runManagedEntry(compilerBytes, selection, platform) {
    const config = readManifest(selection.config);
    const deps = readManifest(selection.deps);
    const target = config.runtimeOptions?.tfm;
    const runtimeTarget = deps.runtimeTarget?.name;
    if (typeof target !== "string" || typeof runtimeTarget !== "string")
        throw Error("The original runtime configuration and dependency target are required.");
    // Issue #299: as hostfxr, resolve the shared frameworks before anything is compiled.
    const frameworks = resolveFrameworks(config, frameworkInventory(selection));
    if (!frameworks.ok) return {
        entry: selection.entry.path, entryToken: selection.entryToken, target, runtimeTarget,
        state: "framework-missing", exitCode: frameworkMissingExitCode, missingFramework: frameworks.missing,
        stderr: frameworkMissingMessage(frameworks, selection.entry.path)
    };

    const companions = readManagedCompanions(selection, deps, runtimeTarget);
    // A module compiled natively ahead of time (platform.prebuilt = { code, traps }, from the native
    // trapping build: Census --trap-entry) runs as is. Compiling a large app such as WinForms inside
    // the page takes over an hour; small apps keep the in-page compile below.
    const prebuilt = platform?.prebuilt;
    // A prebuilt module needs the self-hosted compiler only for its embedded-resource lookups
    // (standardwasm:resources reserveName/locate); skip compiling the compiler otherwise.
    const progress = platform?.progress ?? (() => {});
    const prebuiltModule = prebuilt ? await WebAssembly.compile(prebuilt.code) : null;
    if (prebuilt) progress("prebuilt module compiled");
    const needsCompiler = !prebuiltModule || WebAssembly.Module.imports(prebuiltModule)
        .some(item => item.module === "standardwasm:resources" && item.name !== "memory");
    let compiler = {};
    if (needsCompiler) {
        const compilerModule = await WebAssembly.compile(compilerBytes);
        if (WebAssembly.Module.imports(compilerModule).length)
            throw Error("Expected the standalone self-hosted StandardWasm compiler.");
        compiler = (await WebAssembly.instantiate(compilerModule)).exports;
        if (prebuilt) progress("self-hosted compiler ready (resource lookups)");
    }
    function upload(bytes) {
        const source = compiler.CreateBytes(bytes.length);
        bytes.forEach((value, index) => compiler.SetByte(source, index, value));
        return source;
    }
    const entryToken = selection.entryToken;
    // The PE reader verified the MethodDef token. The compiler takes its row.
    const row = entryToken & 0xffffff;
    const result = { entry: selection.entry.path, entryToken, target, runtimeTarget };
    const origins = !prebuilt && compiler.BundleModuleOrigins?.() === 1;
    let compile, location, trapWarnings, trapMessages;
    if (prebuilt) {
        compile = null;
        if (prebuilt.traps) result.traps = prebuilt.traps;
    } else if (companions.length === 0 && !origins) {
        const source = upload(selection.entry.bytes);
        compile = output => compiler.Compile(source, row, output);
    } else {
        const [bundle, entries] = packEntry(selection.entry, companions, row, origins, true);
        const source = upload(bundle), manifest = upload(entries);
        if (platform?.traps && typeof compiler.CompileBundleTrapping === "function") {
            // Decision 0180 (opt in): a method whose compile is a located -2 becomes a run-time trap.
            location = compiler.CreateDiagnostic();
            trapWarnings = compiler.CreateTrapWarnings(1 << 16);
            trapMessages = compiler.CreateBytes(1 << 24);
            compile = output => compiler.CompileBundleTrapping(source, manifest, output, location, trapWarnings, trapMessages);
        } else if (typeof compiler.CompileBundleDetailed === "function") {
            location = compiler.CreateDiagnostic();
            compile = output => compiler.CompileBundleDetailed(source, manifest, output, location);
        } else if (typeof compiler.CompileBundle === "function") {
            compile = output => compiler.CompileBundle(source, manifest, output);
        } else throw Error("This compiler build does not support managed assembly bundles.");
    }

    // The compiler sizes several working tables from this capacity. Retry
    // workspace exhaustion with the same uploaded inputs and cap browser memory use.
    // A trapping build (decision 0180) compiles everything it reaches, so it may need more room.
    let code, length;
    if (prebuilt) {
        code = prebuilt.code instanceof Uint8Array ? prebuilt.code : new Uint8Array(prebuilt.code);
        length = code.length;
    } else {
        const maximumCapacity = (trapWarnings ? 128 : 8) * 1024 * 1024;
        let capacity = 1024 * 1024;
        let output = compiler.CreateBytes(capacity);
        length = compile(output);
        while (length === -3 && capacity < maximumCapacity) {
            capacity *= 2;
            output = compiler.CreateBytes(capacity);
            length = compile(output);
        }
        // Decision 0180: each trap's method, located site and message, in bundle order.
        if (trapWarnings) result.traps = readTraps(compiler, trapWarnings, trapMessages);
        if (length < 0) {
            if (location) result.diagnostic = [0, 1, 2].map(index => compiler.ReadDiagnostic(location, index));
            return { ...result, state: "unsupported", compilerStatus: length };
        }
        if (!length || length > capacity) throw Error("The self-hosted compiler returned an invalid module length.");
        code = Uint8Array.from({ length }, (_, i) => compiler.ReadByte(output, i));
    }
    const module = prebuiltModule ?? await WebAssembly.compile(code);
    // File input exposes no Windows host path. Each launched program gets a
    // virtual working directory unless its platform supplies another one.
    const includedFrameworks = config.runtimeOptions?.includedFrameworks;
    const isDesktop = framework => framework?.name === "Microsoft.WindowsDesktop.App";
    const win32Desktop = frameworks.frameworks.some(isDesktop) ||
        (Array.isArray(includedFrameworks) && includedFrameworks.some(isDesktop));
    // Decision 0089: a desktop app's native function pointers (calli through GetProcAddress results)
    // resolve in the instance's registry. The launcher adds no libraries beyond the built-in desktop
    // ones, so an unregistered target fails at its call ("unregistered dynamic export token"), not at
    // instantiation. A platform's own provider replaces this one.
    // #232: desktop launches register the kernel32 exports .NET resolves by name (desktop-kernel32.mjs).
    // Stage 891: and the System32 modules WinForms loads by name, comctl32 and uxtheme (desktop-system-modules.mjs).
    const win32FileSystem = launchFileSystem(selection);
    const desktopLibraries = win32Desktop
        ? { configureNativeLibraries: registry => {
            registerDesktopKernel32(registry, win32FileSystem.tempDirectory);
            registerDesktopSystemModules(registry);
        } } : {};
    const services = { win32FileSystem, win32Desktop, ...desktopLibraries, ...platform };
    // #232 (lane C3b): a prebuilt module's bundle owners follow the bundle it was compiled from (Census order: the
    // entry assembly, then the census pack), not this launch's asset order. Its embedded-resource lookups
    // (standardwasm:resources, by owner index) must read those images; otherwise a framework assembly's
    // GetManifestResourceStream searches another assembly and returns null.
    if (prebuilt?.bundle) services.resourceImages = unpackBundleImages(prebuilt.bundle);
    // #232 (lane C3b): platform.stopAtIdle (winforms:traps' "ran" check) ends the launch at the message loop's first
    // idle with a visible top-level window: the guest is about to suspend in GetMessageW or WaitMessage with nothing
    // queued, so every pending paint has been delivered. The result is state "ran" and that window's client pixels.
    let idleFrame, reachedIdle;
    const idle = new Promise(resolve => { reachedIdle = resolve; });
    if (platform?.stopAtIdle) services.onMessageLoopIdle = adapter => {
        if (idleFrame) return;
        const hwnd = adapter.topLevelWindows().find(candidate => adapter.windowInfo(candidate)?.visible);
        progress("message loop idle; top-level windows " + JSON.stringify(adapter.topLevelWindows().map(candidate =>
            [candidate, adapter.windowInfo(candidate)?.visible ?? null])));
        if (hwnd === undefined) return;
        idleFrame = captureClientArea(adapter, hwnd);
        reachedIdle();
    };
    const instance = await instantiateManagedModule(module, compiler, [selection.entry, ...companions],
        {}, selection.executablePath, undefined, undefined, services);
    const { exports } = instance;
    progress("instantiated; running the entry point");
    if (typeof exports.run !== "function" || exports.run.length !== 0)
        throw Error("This entry host supports a parameterless managed entry point.");
    // Decision 0232: hostfxr's AppContext properties, before any managed code runs.
    setHostAppContextData(exports, {
        APP_CONTEXT_BASE_DIRECTORY: appBaseDirectory(services.win32FileSystem?.currentDirectory ?? virtualExecutableDirectory,
            selection.entry?.path)
    });
    let exitCode;
    try {
        if (platform?.stopAtIdle) {
            // The message loop suspends the guest (JSPI), so the entry runs through WebAssembly.promising.
            const run = typeof instance.promising === "function" ? instance.promising("run") : WebAssembly.promising(exports.run);
            const outcome = await Promise.race([run().then(value => ({ value })), idle.then(() => ({ idle: true }))]);
            if (outcome.idle) {
                const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", code));
                return { ...result, state: "ran", frame: idleFrame, moduleBytes: length,
                    moduleSha256: Array.from(digest, value => value.toString(16).padStart(2, "0")).join("") };
            }
            exitCode = outcome.value;
        } else exitCode = exports.run();
    } catch (error) {
        // Decision 0180: "\0trapMethod" holds the ordinal + 1 of the trap that fired last.
        const fired = trapWarnings || prebuilt?.traps ? exports["\0trapMethod"]?.value ?? 0 : 0;
        // A managed exception that escapes the entry point is the program's outcome (the CLR ends the
        // process with an unhandled exception), not a host failure. A WebAssembly.Exception has no
        // message, so report it as its own state instead of rethrowing it to the worker.
        if (!fired && error instanceof WebAssembly.Exception) {
            const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", code));
            // Which exception tag it travels on: a framework tag names its type (nullReference, ...);
            // "object" carries any other managed exception object.
            const tag = WebAssembly.Module.exports(module).filter(item => item.kind === "tag")
                .find(item => error.is(exports[item.name]))?.name.slice(1) ?? null;
            // A trapping build names the object's type (ExceptionTypes: "\0exceptionType" and the
            // standardwasm.exceptionTypes section of Namespace.Name strings).
            let type = null;
            const typeOf = exports["\0exceptionType"];
            const [section] = WebAssembly.Module.customSections(module, "standardwasm.exceptionTypes");
            if (tag === "object" && typeof typeOf === "function" && section) {
                const index = typeOf(error.getArg(exports["\0object"], 0));
                const bytes = new Uint8Array(section);
                let at = 0;
                const leb = () => { let value = 0, shift = 0, byte; do { byte = bytes[at++]; value |= (byte & 0x7f) << shift; shift += 7; } while (byte & 0x80); return value; };
                const names = Array.from({ length: leb() }, () => { const length = leb(); at += length; return new TextDecoder().decode(bytes.subarray(at - length, at)); });
                type = names[index] ?? null;
            }
            return { ...result, state: "exception", tag, type, message: "An unhandled managed exception escaped the entry point.",
                moduleBytes: length, moduleSha256: Array.from(digest, value => value.toString(16).padStart(2, "0")).join("") };
        }
        if (!fired) throw error;
        const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", code));
        // Lane C3b (#232): the trap's call stack (function names when the build has a name section, as
        // winforms:traps --names gives it), so a trap reached from startup shows who reached it.
        const stack = typeof error?.stack === "string" ? error.stack.split("\n").slice(0, 60).join("\n") : null;
        return { ...result, state: "trapped", trap: result.traps[fired - 1] ?? { ordinal: fired }, stack,
            moduleBytes: length, moduleSha256: Array.from(digest, value => value.toString(16).padStart(2, "0")).join("") };
    }
    if (!Number.isInteger(exitCode)) throw Error("This entry host expects a scalar integer exit result.");
    const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", code));
    const moduleSha256 = Array.from(digest, value => value.toString(16).padStart(2, "0")).join("");
    return { ...result, state: "finished", exitCode, moduleBytes: length, moduleSha256 };
}

// Decision 0180: the trapping build's summary. warnings: [count, then (assembly, MethodDef row, site
// assembly, site MethodDef row, site IL offset, message length) per trap]; messages: ASCII, concatenated.
function readTraps(compiler, warnings, messages) {
    const count = compiler.ReadWarning(warnings, 0), traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
        const size = field(5);
        let message = "";
        for (let k = 0; k < size; k++) message += String.fromCharCode(compiler.ReadByte(messages, at + k));
        at += size;
        traps.push({ ordinal: i + 1, assembly: field(0), methodDef: field(1), site: [field(2), field(3), field(4)], message });
    }
    return traps;
}

// #232 (lane C3b): a top-level window's client area at the message loop's idle: its text, rectangles and pixels (the
// window surface's 32-bpp DIB values, 0x00RRGGBB with GDI's alpha byte, rows top-down), base64 little-endian.
function captureClientArea(adapter, hwnd) {
    const { outer, client } = adapter.windowInfo(hwnd);
    const width = client[2] - client[0], height = client[3] - client[1];
    const surface = adapter.windowSurface(hwnd);
    const pixels = surface && width > 0 && height > 0
        ? surface.read(client[0] - outer[0], client[1] - outer[1], width, height) : new Uint32Array(0);
    let binary = "";
    const bytes = new Uint8Array(pixels.buffer, pixels.byteOffset, pixels.byteLength);
    for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
    return { hwnd: hwnd >>> 0, outer: [...outer], client: [...client], width, height, surface: !!surface, pixels: btoa(binary) };
}
