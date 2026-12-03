// Decision 0148 item 3: the host calls a guest vtable slot it read from memory 0.
//
// A COM object in guest memory starts with its vtable pointer, and each vtable word is either a
// table-2 slot of a guest function (usually an [UnmanagedCallersOnly] static) or a host token (0x10000000
// and above, decision 0148 item 1). The module exports one dispatcher per word ABI,
// `standardwasm:callback:<i32|void>(i32,...)`, taking (slot, word...). The host may call it only
// synchronously, inside the import that is running (decision 0026): GDI+ reading a managed IStream
// during GdipLoadImageFromStream, shlwapi's IStream_Read, and so on.

const prefix = "standardwasm:callback:";
const firstHostToken = 0x10000000;

export function createGuestCallbacks() {
    let dispatchers = null;
    let nativeCall = null;

    // Called once the instance exists. hostCall(token, words, returns) resolves host tokens.
    function bind(exports, hostCall) {
        dispatchers = new Map();
        for (const [name, value] of Object.entries(exports))
            if (name.startsWith(prefix) && typeof value === "function") dispatchers.set(name.slice(prefix.length), value);
        nativeCall = hostCall;
    }

    function abi(words, returns) {
        return (returns ? "i32(" : "void(") + words.map(() => "i32").join(",") + ")";
    }

    // Calls the function behind pointer with the given 32-bit words. A guest slot goes through its
    // dispatcher, a host token through the host's own registries.
    function call(pointer, words, returns = true) {
        if (!dispatchers) throw Error("StandardWasm: guest callbacks used before the module was instantiated");
        const target = pointer >>> 0;
        if (target >= firstHostToken) {
            if (!nativeCall) throw Error("StandardWasm: no host registry resolves native pointer 0x" + target.toString(16));
            return nativeCall(target, words, returns);
        }
        const dispatcher = dispatchers.get(abi(words, returns));
        if (!dispatcher)
            throw Error("StandardWasm: the guest has no " + abi(words, returns) + " callback for slot " + target);
        const result = dispatcher(target, ...words);
        return returns ? result | 0 : undefined;
    }

    // object->vtable[slot](object, words...), as a native COM caller does.
    function callVtable(memory, object, slot, words, returns = true) {
        const view = new DataView(memory.buffer);
        const address = object >>> 0;
        if (address === 0 || address + 4 > view.byteLength)
            throw Error("StandardWasm: access violation at native address " + address + " (COM receiver)");
        const vtable = view.getUint32(address, true);
        if (vtable === 0 || vtable + 4 * (slot + 1) > view.byteLength)
            throw Error("StandardWasm: access violation at native address " + vtable + " (COM vtable)");
        return call(view.getUint32(vtable + 4 * slot, true), [address, ...words], returns);
    }

    return { bind, call, callVtable };
}
