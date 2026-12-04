// The host side of managed hash codes, module `standardwasm:runtime`.
//
// identityHash (decision 0162) backs RuntimeHelpers.GetHashCode(object). A Wasm GC object has no
// address, so the host assigns each managed reference a value on first request and keeps it for the
// reference's lifetime. A WeakMap holds managed objects, so an entry dies with its object. An i31ref
// arrives in JavaScript as a number; it cannot be a WeakMap key, and equal i31refs are the same
// reference, so those live in a Map keyed by the number. Values follow CoreCLR's range (positive,
// 26 bits, never 0) from an instance-scoped xorshift32 sequence. They differ from CoreCLR's own,
// which are unspecified and already differ between runs; the identity contract is kept exactly.
// null hashes to 0.
//
// stringHashSeed (decision 0163) is String.GetHashCode's Marvin seed, Marvin.DefaultSeed on the CLR:
// random per instance, as CoreCLR's is per process. A test may pass a fixed `stringSeed` (BigInt) to
// compare exact hash values with CoreLib's Marvin.
export function createRuntimeHashHost({ identitySeed = 0x2545f491, stringSeed } = {}) {
    const objects = new WeakMap();
    const scalars = new Map();
    let state = identitySeed >>> 0 || 1;
    let seed = stringSeed;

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
        },
        // RuntimeHelpers.TryGetHashCode (lane A, Stage 799): the value identityHash already assigned, or 0. It never
        // assigns one, as the CLR's TryGetHashCode reads only a hash already stored in the object header.
        identityHashPeek(reference) {
            if (reference === null || reference === undefined) return 0;
            return (typeof reference === "number" ? scalars : objects).get(reference) ?? 0;
        },
        stringHashSeed() {
            if (seed === undefined) {
                const words = new Uint32Array(2);
                globalThis.crypto.getRandomValues(words);
                seed = BigInt(words[0]) | BigInt(words[1]) << 32n;
            }
            return BigInt.asIntN(64, seed);
        }
    };
}
