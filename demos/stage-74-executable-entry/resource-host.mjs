import { createUser32Registry } from "./user32-host.mjs";
import { createWindowClassQueries } from "./window-class-queries.mjs";
import { createWindowState } from "./window-state.mjs";
import { comImportModule, isNativeImportModule, nativeImports, nativeIndirectImportModule, nativeKey, windowsClock, windowsScalars } from "../../scripts/native-imports.mjs";
import { comActivationName, createComHost, isComDispatchSignature } from "./com-host.mjs";
import { callbackImportModule, createCallbackImports, parseRetainName } from "./callback-host.mjs";
import { createNativeCallImports, nativeCallModule, parseNativeCallName } from "./native-call-host.mjs";
import { createGuestCallbacks } from "./guest-callbacks.mjs";
import { createStreamHelpers } from "./stream-helpers.mjs";
import { createDynamicLibraryHost, createNativeIndirectDispatch, nativeIndirectSignature, scopedUtf16Signature } from "./dynamic-library-host.mjs";
import { bindMonoLocale, monoLocaleEntry, monoLocaleModule } from "./mono-locale-host.mjs";
import { createNativeSymbolLookup, createWin32Host, win32ImportModule, win32ImportNames, win32MemoryImports } from "./win32-host.mjs";
import { createWindowsVersionHost, windowsVersionModule } from "./windows-version.mjs";
import { createPlatformServices } from "./platform-services.mjs";
import { createGdiHost } from "./gdi-host.mjs";
import { createPresenterSource } from "./presenter.mjs";
import { createRuntimeHashHost } from "../../scripts/runtime-hash-host.mjs";
import { createWindowManagerAdapter } from "./window-adapter.mjs";
import { createGdiPalettes } from "./gdi-palettes.mjs";
import { createGdiplusHost } from "./gdiplus-host.mjs";
import { createGdiplusCodecs } from "./gdiplus-codecs.mjs";
import { createGdiplusFonts } from "./gdiplus-fonts.mjs";
import { createGdiplusText } from "./gdiplus-text.mjs";
import { createMemoryStreams } from "./memory-streams.mjs";
import { createIconHost } from "./icon-host.mjs";
import { useIconImages } from "./window-cursor.mjs";
import { createUxThemeHost } from "./uxtheme-host.mjs";

export const resourceImportModule = "standardwasm:resources";

const pageSize = 65536;
const nullName = -8n, emptyName = -9n, malformed = -1n;
const createMemory = () => new WebAssembly.Memory({ initial: 1 });

// The module asks for writable scratch for its UTF-16 name. Successful lookups
// return a stable address in this memory, which stays alive with the instance.
export function createResourceHost(compiler, images) {
    const memory = createMemory();
    const handles = new Array(images.length);
    const resources = images.map(() => new Map());
    const decoder = new TextDecoder("utf-16le", { ignoreBOM: true });
    const encoder = new TextEncoder();
    let next = 0, limit = 0;
    let scratch = 0;
    let scratchCapacity = 0;

    function upload(bytes) {
        const result = compiler.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) compiler.SetByte(result, i, bytes[i]);
        return result;
    }

    function allocate(bytes) {
        const length = Math.max(1, bytes);
        let address = Math.ceil(next / 8) * 8;
        if (length > limit - address) {
            // Claim newly appended pages. The application's memory allocator
            // may also grow memory and owns pages that it appended itself.
            const pages = Math.ceil(length / pageSize);
            address = memory.grow(pages) * pageSize;
            limit = address + pages * pageSize;
        }
        next = address + length;
        return address;
    }

    function reserveName(units) {
        if (!Number.isInteger(units) || units < 0) throw RangeError("Invalid managed resource name length");
        if (!scratch || units > scratchCapacity) {
            const capacity = Math.max(32, units, Math.min(0x7fffffff, scratchCapacity * 2));
            scratch = allocate(capacity * 2);
            scratchCapacity = capacity;
        }
        return scratch;
    }

    function locate(owner, pointer, units) {
        const address = pointer >>> 0;
        if (address === 0) return nullName;
        if (!Number.isInteger(units) || units < 0 || units > scratchCapacity || address !== scratch ||
            !Number.isInteger(owner) || owner < 0 || owner >= images.length) return malformed;

        // CoreCLR's Windows QCall directly receives a NUL-terminated name.
        const nameUnits = new DataView(memory.buffer, address, units * 2);
        let length = 0;
        while (length < units && nameUnits.getUint16(length * 2, true) !== 0) length++;
        if (!length) return emptyName;
        const name = decoder.decode(new Uint8Array(memory.buffer, address, length * 2));
        const cache = resources[owner];
        const previous = cache.get(name);
        if (previous !== undefined) return previous;

        const image = images[owner];
        const handle = handles[owner] ??= upload(image);
        const range = compiler.FindEmbeddedResource(handle, upload(encoder.encode(name)));
        if (range < 0n) return range;
        const offset = Number(range & 0xffffffffn);
        const bytes = Number(range >> 32n);
        if (offset > image.length || bytes > image.length - offset) return malformed;

        const payload = allocate(bytes);
        new Uint8Array(memory.buffer, payload, bytes).set(image.subarray(offset, offset + bytes));
        const packed = (BigInt(bytes) << 32n) | BigInt(payload);
        cache.set(name, packed);
        return packed;
    }

    return { memory, imports: { [resourceImportModule]: { memory, reserveName, locate } } };
}

const threadingModule = "standardwasm:threading";
const runtimeModule = "standardwasm:runtime";
const fatalImportModule = "standardwasm:fatal";
const fatalImportNames = new Set(["write", "terminate"]);

export function createMonitorHost() {
    // Compiled managed execution is synchronous on one Wasm agent. Identity
    // stays in the GC, and unused monitor keys can be collected.
    const depth = new WeakMap();
    return {
        // delta 1 enters, -1 exits (0 for an unmatched Exit). Decision 0144: delta 0 asks whether this
        // thread holds the lock (Pulse, PulseAll, Wait); delta 2 is a Monitor.Wait that only another
        // thread's Pulse could end, which a one-thread launch can never deliver.
        changeMonitorDepth(target, delta) {
            const current = depth.get(target) ?? 0;
            if (delta === 0) return current > 0 ? 1 : 0;
            if (delta === 2)
                throw new Error("StandardWasm: Monitor.Wait without a zero timeout would wait for another thread's " +
                    "Pulse, but a launch runs managed code on one thread (decision 0144).");
            if (delta === -1 && current === 0) return 0;
            const next = current + delta;
            if (next === 0) depth.delete(target);
            else depth.set(target, next);
            return 1;
        }
    };
}

const resourceImportKinds = new Map([
    ["memory", "memory"], ["reserveName", "function"], ["locate", "function"]
]);

export function instantiateManagedModule(module, compiler, assets, runtimeImports = {}, executablePath, windows, configureCom, platform = {}) {
    // Decision 0148: host calls into guest vtable slots, bound to the instance's dispatchers below.
    const guestCallbacks = createGuestCallbacks();
    const requestedFatal = new Set();
    const requestedResources = new Set();
    const requestedWin32 = new Set();
    let wantsMonitor = false;
    let wantsDebugger = false;
    let wantsIdentityHash = false;
    let wantsIdentityHashPeek = false;
    let wantsStringHashSeed = false;
    let wantsWindowsVersion = false;
    let wantsNative = false;
    const requestedCom = new Set();
    let wantsNativeSymbol = false;
    let wantsMonoLocale = false;
    const nativeIndirectRequests = new Set();
    const requestedCallbacks = new Set();
    const requestedNativeCalls = new Set();
    for (const { module: owner, name, kind } of WebAssembly.Module.imports(module)) {
        if (owner === fatalImportModule) {
            if (kind !== "function" || !fatalImportNames.has(name) || requestedFatal.has(name))
                throw Error("The generated module requests an invalid fatal runtime import.");
            requestedFatal.add(name);
            continue;
        }
        if (owner === resourceImportModule) {
            if (resourceImportKinds.get(name) !== kind || requestedResources.has(name))
                throw Error("The generated module requests an invalid resource import.");
            requestedResources.add(name);
            continue;
        }
        if (owner === threadingModule) {
            if (kind !== "function" || name !== "changeMonitorDepth" || wantsMonitor)
                throw Error("The generated module requests an invalid monitor import.");
            wantsMonitor = true;
            continue;
        }
        if (owner === runtimeModule) {
            // Decision 0162: identityHash backs RuntimeHelpers.GetHashCode(object).
            if (kind === "function" && name === "identityHash" && !wantsIdentityHash) {
                wantsIdentityHash = true;
                continue;
            }
            // Lane A (Stage 799): RuntimeHelpers.TryGetHashCode reads the identity table without assigning.
            if (kind === "function" && name === "identityHashPeek" && !wantsIdentityHashPeek) {
                wantsIdentityHashPeek = true;
                continue;
            }
            // Decision 0163: String.GetHashCode's Marvin seed.
            if (kind === "function" && name === "stringHashSeed" && !wantsStringHashSeed) {
                wantsStringHashSeed = true;
                continue;
            }
            if (kind !== "function" || name !== "isDebuggerAttached" || wantsDebugger)
                throw Error("The generated module requests an invalid managed runtime import.");
            wantsDebugger = true;
            continue;
        }
        if (owner === win32ImportModule) {
            if (kind !== "function" || !win32ImportNames.has(name) || requestedWin32.has(name))
                throw Error("The generated module requests an invalid Win32 import.");
            requestedWin32.add(name);
            continue;
        }
        if (owner === windowsVersionModule) {
            if (kind !== "function" || name !== "rtlGetVersion" || wantsWindowsVersion)
                throw Error("The generated module requests an invalid Windows version import.");
            wantsWindowsVersion = true;
            continue;
        }
        if (owner === comImportModule) {
            if (kind !== "function" || (name !== comActivationName && !isComDispatchSignature(name)) || requestedCom.has(name))
                throw Error("The generated module requests an invalid COM dispatch import.");
            requestedCom.add(name);
            continue;
        }
        if (owner === nativeCallModule) {
            if (kind !== "function" || !parseNativeCallName(name) || requestedNativeCalls.has(name))
                throw Error("The generated module requests an invalid native-call import.");
            requestedNativeCalls.add(name);
            continue;
        }
        if (owner === callbackImportModule) {
            if (kind !== "function" || !parseRetainName(name) || requestedCallbacks.has(name))
                throw Error("The generated module requests an invalid callback import.");
            requestedCallbacks.add(name);
            continue;
        }
        if (owner === nativeIndirectImportModule) {
            if (kind !== "function" || (name !== nativeIndirectSignature && name !== scopedUtf16Signature) ||
                nativeIndirectRequests.has(name))
                throw Error("The generated module requests an invalid native indirect import.");
            nativeIndirectRequests.add(name);
            continue;
        }
        if (isNativeImportModule(owner)) {
            wantsNative = true;
            if (owner === "native:QCall" && name === "NativeLibrary_GetSymbol" && kind === "function")
                wantsNativeSymbol = true;
            if (owner === monoLocaleModule && name === monoLocaleEntry && kind === "function")
                wantsMonoLocale = true;
            continue;
        }
        const group = Object.hasOwn(runtimeImports, owner) ? runtimeImports[owner] : undefined;
        // A WebAssembly.Suspending import (Stage 151, decision 0079) is a function import too.
        const value = group && Object.hasOwn(group, name) ? group[name] : undefined;
        const callable = typeof value === "function" ||
            (typeof WebAssembly.Suspending === "function" && value instanceof WebAssembly.Suspending);
        if (!group || kind !== "function" || !callable)
            throw Error("The generated module requests an unsupported runtime import.");
    }
    if ([...requestedWin32].some(name => win32MemoryImports.has(name)) && !requestedResources.has("memory"))
        throw Error("The requested Win32 functions require the StandardWasm memory import.");
    if (wantsWindowsVersion && !requestedResources.has("memory"))
        throw Error("Windows version queries require the StandardWasm memory import.");
    if (requestedCom.size && !requestedResources.has("memory"))
        throw Error("COM dispatch requires the StandardWasm memory import.");
    const wantsNativeIndirect = nativeIndirectRequests.size !== 0;
    if (wantsNativeSymbol && !requestedResources.has("memory"))
        throw Error("Native symbol lookup requires the StandardWasm memory import.");
    if (wantsMonoLocale && !requestedResources.has("memory"))
        throw Error("Mono locale lookup requires the StandardWasm memory import.");
    if (wantsNativeIndirect && !requestedResources.has("memory"))
        throw Error("Native indirect dispatch requires the StandardWasm memory import.");
    if (wantsNativeIndirect && typeof platform?.configureNativeLibraries !== "function")
        throw Error("Native indirect dispatch requires an explicit browser library provider.");

    let memory;
    // The platform families run on the same emulated CLR thread. Keep the
    // system and saved error slots shared within one instance and isolated across instances.
    const errors = { system: 0, pinvoke: 0 };
    let imports = { ...runtimeImports };
    if (requestedResources.size === 1 && requestedResources.has("memory")) {
        memory = createMemory();
        imports[resourceImportModule] = { memory };
    } else if (requestedResources.size) {
        if (requestedResources.size !== resourceImportKinds.size || typeof compiler.FindEmbeddedResource !== "function")
            throw Error("The generated module requires the complete StandardWasm resource contract.");
        // The bundle owner indices use this same image order, starting at zero.
        // platform.resourceImages (a prebuilt module): the images of the bundle it was compiled from, in owner order.
        const resource = createResourceHost(compiler, platform.resourceImages ?? assets.map(asset => asset.bytes));
        memory = resource.memory;
        imports = { ...imports, ...resource.imports };
    }
    let dynamicLibraries;
    const requestedLibrary = requestedWin32.has("loadLibraryExW") || requestedWin32.has("getProcAddress") ||
        requestedWin32.has("callWindowProcW") || requestedWin32.has("registerClassW") || requestedWin32.has("createWindowExW") ||
        requestedWin32.has("setWindowLongW") || requestedWin32.has("setWindowLongPtrW") || requestedWin32.has("setClassLongW") ||
        requestedWin32.has("getModuleHandleW") &&
        (platform?.win32Desktop === true || typeof platform?.configureNativeLibraries === "function");
    if (wantsNativeIndirect || wantsNativeSymbol || requestedLibrary || requestedCallbacks.size || requestedNativeCalls.size) {
        dynamicLibraries = createDynamicLibraryHost(errors);
        // Only the guest's own retain imports mint managed callback tokens (decision 0130).
        const { invoke, invokeScoped, hasTarget, retainCallback, ...registry } = dynamicLibraries;
        if (requestedCallbacks.size) imports[callbackImportModule] = createCallbackImports(requestedCallbacks, retainCallback);
        platform?.configureNativeLibraries?.({ memory, errors, ...registry });
        if (wantsNativeIndirect) {
            const dispatch = {};
            if (nativeIndirectRequests.has(nativeIndirectSignature))
                dispatch[nativeIndirectSignature] = createNativeIndirectDispatch(invoke);
            if (nativeIndirectRequests.has(scopedUtf16Signature))
                dispatch[scopedUtf16Signature] = createNativeIndirectDispatch(invokeScoped, true);
            imports[nativeIndirectImportModule] = dispatch;
        }
    }
    let gdi, nativeRegistry;
    if (wantsNative) {
        // Pointer entries such as the kernel32 clock (decision 0104) dereference memory 0.
        if (memory) errors.memory = memory;
        // Lane E platform services; the window state they create is the one the USER32 host gets below.
        const services = createPlatformServices({ windows: windows ??= createWindowState(), apartment: platform?.apartment,
            filesystem: platform?.win32FileSystem, culture: platform?.culture, icu: platform?.icu, timeZone: platform?.timeZone });
        const registry = wantsNativeSymbol ? { ...windowsScalars, ...windowsClock, ...services,
            "qcall!NativeLibrary_GetSymbol": createNativeSymbolLookup(memory, dynamicLibraries, errors)
        } : { ...windowsScalars, ...windowsClock, ...services };
        // Decision 0152 (Stage 419): FreeLibrary releases the launch's dynamic-library handles. Without that
        // host the launch holds no module handle, so every handle is ERROR_MOD_NOT_FOUND.
        registry["kernel32!FreeLibrary"] = dynamicLibraries ? (state, module) => dynamicLibraries.freeLibrary(module)
            : state => { state.system = 126; return 0; };
        // #232 (lane C3b): platform.onMessageLoopIdle(adapter) hears when the message loop goes idle (winforms:traps).
        windows ??= createWindowState();
        const onIdle = typeof platform?.onMessageLoopIdle === "function"
            ? () => platform.onMessageLoopIdle(createWindowManagerAdapter(windows)) : undefined;
        Object.assign(registry, createUser32Registry(windows, { onIdle }));
        // Lane D2, decision 0170: GetClassNameW and GetClassLongW over win32-host's class state.
        Object.assign(registry, createWindowClassQueries(windows));
        // Stage 441: activation writes WINDOWPOS into memory 0.
        if (memory) windows.useMemory(memory);
        // Lane D, decision 0116. The same GDI host mints the USER32 window DCs below.
        gdi = createGdiHost({ displayCapabilities: platform?.displayCapabilities, extensions: [createGdiPalettes] });
        Object.assign(registry, gdi.registry);
        windows.useGdi(gdi); // Stage 443: the browser-drawn frame draws through this GDI host.
        windows.useDisplayCapabilities(platform?.displayCapabilities); // Stage 448: GetDpiForSystem
        // Lane D, decision 0128: a launch that can show windows (platform.present posts to the
        // page) presents each top-level window's surface. EndPaint and ReleaseDC are the paint
        // completion points; window-manager changes arrive through lane C3's adapter.
        if (typeof platform?.present === "function") {
            const presenter = createPresenterSource({ adapter: createWindowManagerAdapter(windows), post: platform.present });
            gdi.onWindowDCReleased(surface => {
                presenter.surfaceReleased(surface);
                presenter.flush();
            });
        }
        // Lane D2: icons (decision 0139), and GDI+ (decision 0135) over them.
        // LoadIconW/LoadImageW with an hInstance read the module's PE image through win32-host's
        // moduleImage (#417); win32-host is created below, only when the module imports it.
        const icons = createIconHost({ gdi, moduleImage: handle => imports[win32ImportModule]?.moduleImage(handle) });
        useIconImages(windows, icons.iconImage); // SetCursor shows created cursors (lane C3)
        Object.assign(registry, icons.registry);
        // Lane D2: PNG/BMP decoding from host memory streams (decision 0146), and GDI+ fonts and
        // families over the captured design metrics (decision 0149).
        Object.assign(registry, createMemoryStreams().registry);
        Object.assign(registry, createStreamHelpers(guestCallbacks));
        Object.assign(registry, createGdiplusHost({ gdi, iconImage: icons.iconImage, callbacks: guestCallbacks, extensions: [createGdiplusCodecs, createGdiplusFonts, createGdiplusText] }).registry);
        // Lane D, decision 0125: uxtheme draws through the same GDI host.
        Object.assign(registry, createUxThemeHost({ gdi, appThemed: platform?.visualStyles !== false,
            dpi: platform?.displayCapabilities?.[88] ?? 96, windows }).registry);
        if (wantsMonoLocale && platform?.monoLocaleIcu !== undefined)
            registry[nativeKey(monoLocaleModule, monoLocaleEntry)] = bindMonoLocale(memory, platform.monoLocaleIcu);
        Object.assign(imports, nativeImports(module, registry, errors));
        nativeRegistry = registry;
    }
    if (requestedWin32.size) {
        const usesModules = requestedWin32.has("getModuleHandleW") || requestedWin32.has("createActCtxW");
        const usesFileSystem = requestedWin32.has("getFullPathNameW") || requestedWin32.has("getLongPathNameW") ||
            requestedWin32.has("deleteFileW") || requestedWin32.has("createActCtxW");
        const filesystem = usesFileSystem ? platform?.win32FileSystem : undefined;
        if (memory) (windows ??= createWindowState()).useMemory(memory);
        imports[win32ImportModule] = createWin32Host(memory, executablePath, usesModules ? assets : [], windows, errors, dynamicLibraries,
            platform?.windowCreationMetrics, filesystem, platform?.win32Desktop === true, platform?.displayCapabilities, platform?.onWinEvent,
            gdi);
        // Lane D2, decision 0170: the system classes paint through the launch's gdi32, user32 and
        // uxtheme entries.
        if (nativeRegistry) imports[win32ImportModule].useNativeRegistry?.(nativeRegistry);
    }
    let comHost;
    // Decision 0148: a native-call import may reach a COM registry token, so the registry exists too.
    if (requestedCom.size || requestedNativeCalls.size && memory) {
        comHost = createComHost(memory);
        const { imports: dispatch, registerInterface, registerClass } = comHost;
        // Only the platform can register browser implementations for this launch.
        const configure = configureCom ?? platform?.configureCom;
        configure?.({ memory, registerInterface, registerClass });
        if (requestedCom.size) imports[comImportModule] = dispatch;
    }
    if (requestedNativeCalls.size)
        imports[nativeCallModule] = createNativeCallImports(requestedNativeCalls, () => ({ com: comHost, dynamicLibraries }));
    // A host token met while the host calls through a guest vtable (decision 0148).
    const hostCall = (token, words, returns) => {
        const fromCom = comHost?.invokeWords(token, words);
        if (fromCom !== undefined) return fromCom;
        const fromLibrary = dynamicLibraries?.invokeWords(token, words, returns);
        if (fromLibrary !== undefined) return fromLibrary;
        throw Error("StandardWasm: unmanaged call through unregistered native pointer 0x" + (token >>> 0).toString(16));
    };
    const bindCallbacks = result => {
        guestCallbacks.bind((result.instance ?? result).exports, hostCall);
        return result;
    };
    if (wantsWindowsVersion) imports[windowsVersionModule] = createWindowsVersionHost(memory, platform?.windowsVersion);
    if (wantsMonitor) imports[threadingModule] = createMonitorHost();
    if (wantsDebugger || wantsIdentityHash || wantsIdentityHashPeek || wantsStringHashSeed) {
        const runtime = imports[runtimeModule] = {};
        if (wantsDebugger) {
            const debuggerHost = Object.hasOwn(runtimeImports, runtimeModule) ? runtimeImports[runtimeModule] : undefined;
            // A host without a managed debugger reports the ordinary detached state.
            runtime.isDebuggerAttached = () =>
                typeof debuggerHost?.isDebuggerAttached === "function" && debuggerHost.isDebuggerAttached() ? 1 : 0;
        }
        // One table and one seed per instance: identity hashes are fixed for an object's lifetime, and
        // string hashes for the process, as on the CLR.
        const hashes = createRuntimeHashHost();
        if (wantsIdentityHash) runtime.identityHash = hashes.identityHash;
        if (wantsIdentityHashPeek) runtime.identityHashPeek = hashes.identityHashPeek;
        if (wantsStringHashSeed) runtime.stringHashSeed = hashes.stringHashSeed;
    }
    if (requestedFatal.size) {
        if (requestedFatal.size !== fatalImportNames.size)
            throw Error("The generated module requires the complete fatal runtime contract.");
        return import("./fatal-host.mjs").then(({ createFatalHost }) => {
            const fatal = createFatalHost();
            imports[fatalImportModule] = fatal.imports;
            return fatal.instantiate(module, imports).then(bindCallbacks);
        });
    }
    return WebAssembly.instantiate(module, imports).then(bindCallbacks);
}
