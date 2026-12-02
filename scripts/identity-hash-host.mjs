// Decision 0162: the host side of Object identity hash codes, `standardwasm:runtime` / `identityHash`.
// A Wasm GC object has no address, so the host assigns each managed reference a value on first
// request and keeps it for that reference's lifetime. A WeakMap holds managed objects, so an entry
// dies with its object. An i31ref arrives in JavaScript as a number; it cannot be a WeakMap key, and
// equal i31refs are the same reference, so those live in a Map keyed by the number.
//
// Values follow CoreCLR's range (positive, 26 bits, never 0) from a launch-scoped xorshift32
// sequence. They differ from CoreCLR's own values, which are unspecified and already differ between
// runs; only the identity contract is observable, and it is kept exactly. null hashes to 0.
export function createIdentityHashHost(seed = 0x2545f491) {
    const objects = new WeakMap();
    const scalars = new Map();
    let state = seed >>> 0 || 1;

    function next() {
        for (;;) {
            state ^= state << 13; state >>>= 0;
            state ^= state >>> 17;
            state ^= state << 5; state >>>= 0;
            const value = state >>> 6; // 26 bits
            if (value !== 0) return value;
        }
    }

    return {
        identityHash(reference) {
            if (reference === null || reference === undefined) return 0;
            const table = typeof reference === "number" ? scalars : objects;
            let value = table.get(reference);
            if (value === undefined) {
                value = next();
                table.set(reference, value);
            }
            return value;
        }
    };
}
