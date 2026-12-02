// The shared ICU sidecar (decision 0123, #206). It is an isolated Wasm module built by
// demos/stage-336-mono-icu-locale/build-icu.ps1 from Microsoft's stock browser-wasm globalization PAL
// (libSystem.Globalization.Native.a) and ICU archives, exporting the names in icu-exports.txt.
//
// Each sidecar has its own memory and never sees guest memory. Callers copy their inputs in through
// alloc and read their outputs back from memory. The sidecar is built with ALLOW_MEMORY_GROWTH, so
// the `memory` getter must be read again after every call or alloc: an old buffer may be detached.

export function createIcuSidecar(module, icuData) {
    if (!(module instanceof WebAssembly.Module) || !(icuData instanceof Uint8Array) || !icuData.length)
        throw TypeError("The ICU sidecar requires a compiled sidecar module and non-empty ICU data.");
    let wasm;
    const imports = {
        env: { emscripten_notify_memory_growth() {} },
        wasi_snapshot_preview1: {
            proc_exit(code) { throw new WebAssembly.RuntimeError("ICU sidecar exited with " + code); },
            environ_sizes_get(count, size) {
                const view = new DataView(wasm.memory.buffer);
                view.setUint32(count, 0, true);
                view.setUint32(size, 0, true);
                return 0;
            },
            environ_get() { return 0; },
            // ICU's calendar code reads the current time. Clock 0 is realtime (Unix epoch) and clock 1
            // is monotonic; both are written as nanoseconds. Any other clock is EINVAL (28).
            clock_time_get(clock, _precision, output) {
                let nanoseconds;
                if (clock === 0) nanoseconds = BigInt(Date.now()) * 1000000n;
                else if (clock === 1) nanoseconds = BigInt(Math.round(performance.now() * 1e6));
                else return 28;
                new DataView(wasm.memory.buffer).setBigUint64(output >>> 0, nanoseconds, true);
                return 0;
            },
            // The sidecar is built without a file system. Stdio and file calls fail with EBADF (8),
            // so a diagnostic that libc tries to print is reported to its caller, not dropped as written.
            fd_write() { return 8; },
            fd_seek() { return 8; },
            fd_close() { return 8; }
        }
    };
    wasm = new WebAssembly.Instance(module, imports).exports;
    wasm._initialize();

    // udata_setCommonData keeps this pointer, so the data stays allocated for the instance's lifetime.
    const data = wasm.malloc(icuData.length) >>> 0;
    if (!data) throw new WebAssembly.RuntimeError("Unable to allocate the ICU data.");
    new Uint8Array(wasm.memory.buffer, data, icuData.length).set(icuData);
    if (wasm.installIcuData(data) !== 0) throw new WebAssembly.RuntimeError("ICU data initialization failed.");
    // LoadICU initializes ICU from the installed data (ulocdata_getCLDRVersion). Later calls return 1 again.
    if (wasm.GlobalizationNative_LoadICU() !== 1) throw new WebAssembly.RuntimeError("ICU failed to load its data.");

    function call(name, ...words) {
        const entry = typeof name === "string" && name.startsWith("GlobalizationNative_") ? wasm[name] : undefined;
        // An entry the sidecar does not export is an error, never a silent 0.
        if (typeof entry !== "function") throw TypeError("The ICU sidecar does not export " + name + ".");
        if (words.length !== entry.length)
            throw TypeError(name + " takes " + entry.length + " words, not " + words.length + ".");
        return entry(...words);
    }

    return Object.freeze({
        call,
        alloc(bytes) { return wasm.malloc(bytes >>> 0) >>> 0; },
        free(pointer) { wasm.free(pointer >>> 0); },
        get memory() { return wasm.memory; },
        version: call("GlobalizationNative_GetICUVersion") >>> 0,
        exports: wasm
    });
}
