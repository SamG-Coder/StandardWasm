// Decision 0148: a guest `calli` with an unmanaged convention whose pointer is not a table-2 slot.
//
// The guest imports standardwasm:native-call/<stdcall|platform>:<i32|void>(i32,...) with the Wasm type
// (i32 pointer, i32 word...) -> i32 or (). The pointer is a host token: the COM registry's (com-host.mjs)
// or a dynamic-library target (a GetProcAddress export or a retained managed delegate, decision 0130).
// Both start at 0x10000000 or above, above every table-2 slot, so the guest tells them apart from its
// own [UnmanagedCallersOnly] targets by value. Any other pointer is a host error, where the CLR would
// make a wild native call.

export const nativeCallModule = "standardwasm:native-call";

const callName = /^(stdcall|platform):(i32|void)\(((?:i32)(?:,i32)*)?\)$/u;

export function parseNativeCallName(name) {
    const match = callName.exec(name);
    if (!match) return undefined;
    return { words: match[3] ? match[3].split(",").length : 0, returns: match[2] === "i32" };
}

// hosts() returns { com, dynamicLibraries } at call time; either may be undefined.
export function createNativeCallImports(names, hosts) {
    const imports = {};
    for (const name of names) {
        const shape = parseNativeCallName(name);
        if (!shape) throw Error("The generated module requests an invalid native-call import.");
        imports[name] = (pointer, ...words) => {
            if (words.length !== shape.words) throw TypeError("StandardWasm: native call arity mismatch for " + name);
            const { com, dynamicLibraries } = hosts();
            const fromCom = com?.invokeWords(pointer, words);
            if (fromCom !== undefined) return shape.returns ? fromCom | 0 : undefined;
            const fromLibrary = dynamicLibraries?.invokeWords(pointer, words, shape.returns);
            if (fromLibrary !== undefined) return shape.returns ? fromLibrary | 0 : undefined;
            throw Error("StandardWasm: unmanaged call through unregistered native pointer 0x" + (pointer >>> 0).toString(16));
        };
    }
    return imports;
}
