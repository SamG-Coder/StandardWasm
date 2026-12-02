// Decision 0130: managed delegates converted by Marshal.GetFunctionPointerForDelegate<TDelegate>.
//
// The guest imports standardwasm:callbacks/retain:<result>(<words>) with the Wasm type
// (anyref delegate, funcref entry) -> i32. The entry is (delegate, word...) -> word: it invokes the
// delegate and traps if a managed exception escapes (the CLR fail-fasts). The host keeps both for
// the whole launch and returns a dynamic-library token, so every Win32 path that accepts a native
// procedure token (RegisterClassW, SetWindowLongW, CallWindowProcW, CreateWindowExW,
// DispatchMessageW, SendMessageW) calls the managed procedure.
//
// Lifetime: the CLR only requires the caller to keep the delegate alive while native code may call
// the pointer. The host holds every retained delegate until the launch ends and never frees a
// token. That is the documented deviation of decision 0130; a launch that converts an unbounded
// number of distinct delegates grows without bound.
//
// Reentrancy: the host calls an entry only synchronously, inside the import that is delivering the
// message (decision 0026's single-entry rule), never from a timer or a promise continuation.

export const callbackImportModule = "standardwasm:callbacks";

const retainName = /^retain:(i32|void)\(((?:i32)(?:,i32)*)?\)$/u;

// { words, returns } for a valid import name, else undefined.
export function parseRetainName(name) {
    const match = retainName.exec(name);
    if (!match) return undefined;
    return { words: match[2] ? match[2].split(",").length : 0, returns: match[1] === "i32" };
}

// retain imports for the requested names. retainCallback(words, returns, call) registers a target
// with the dynamic-library host and returns its token.
export function createCallbackImports(names, retainCallback) {
    const imports = {};
    for (const name of names) {
        const shape = parseRetainName(name);
        if (!shape) throw Error("The generated module requests an invalid callback import.");
        // The CLR returns the same pointer for the same delegate instance, and a different one for
        // another delegate over the same method. A delegate is a GC reference, so it keys the map.
        const tokens = new Map();
        imports[name] = (delegate, entry) => {
            if (delegate === null || typeof entry !== "function" || entry.length !== shape.words + 1)
                throw TypeError("StandardWasm: invalid managed callback retention");
            let token = tokens.get(delegate);
            if (token === undefined) {
                token = retainCallback(shape.words, shape.returns, (...words) => entry(delegate, ...words));
                tokens.set(delegate, token);
            }
            return token;
        };
    }
    return imports;
}
