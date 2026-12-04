# Stage 782 · Overrides that spell out generic arguments

Run `npm run demo -- stage-782-generic-parameter-signature-match` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

From G4's startup trap list (#232): `RefCountedCache<,,>`'s local functions `Find` @38 and `Add` @47 trapped at the
virtual calls to `IsMatch` and `CreateEntry`. `FontCache` overrides both, but dispatch selected the abstract
declarations and failed. The override's signature names its parameter type as
`RefCountedCache<HFONT, Data, ValueTuple<Font, FONT_QUALITY>>.CacheEntry`, where the declaration says
`CacheEntry<!0,!1,!2>`. Both resolve to the same type, but `BundleSignatures.SamePrimitiveEncoding` then walked the
two encodings one node at a time. A generic parameter on one side stands for a whole type on the other, so
`ValueTuple<…>` misaligned the walk and the override never matched. A one-node argument such as `int` happened to
work. A generic parameter now skips the other side's whole subtree; the resolved types have already compared equal.

The fixture covers the smallest form (`Entry<!0,!1>` against `Base2<string, ValueTuple<string,int>>.Entry`) and the
`FontCache` shape: a nested generic `CacheEntry` class, a tuple key, a `void*` handle struct, a `byte` enum, and an
`out` local function. The x86 CLR runs the same DLL as the oracle, and Edge must match its 2 results.

Not covered here: `FontCache.Data` holds a `WeakReference<Font>`. `WeakReference<T>.TryGetTarget` reaches CoreLib's
`ComAwareWeakReference.ComWeakRefToObject` (CoreLib 881 IL 0x08), which is a separate stop, so the fixture keeps a
direct reference.
