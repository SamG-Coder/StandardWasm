# 0162 · Object identity hash codes from a host side table

Status: proposed with #453. Claude (lane H) wrote it on 2026-12-03. It precedes decision 0163
(root `Object` slots), which needs it for `Object.GetHashCode`.

## Problem

`Object.GetHashCode()` and `RuntimeHelpers.GetHashCode(object)` return an object's **identity
hash**:
- it is fixed for the object's lifetime
- it is the same for every call
- it is independent of the object's contents
- it is 0 for null

WinForms reaches it through `Dictionary<object, …>`, `Hashtable` and `HashSet<T>` over reference
types without an override, through `Object.GetHashCode` on root receivers (#453 bucket 1, 45
methods), and through `RuntimeHelpers.GetHashCode` in `ConditionalWeakTable` and event-handler
lists.

CoreLib implements it as follows (.NET 10, x86 CoreLib row 33045):
`RuntimeHelpers.GetHashCode(object o)` calls the InternalCall `TryGetHashCode(o)`, which reads a
hash already stored in the object header or sync block. If that returns 0, it calls a worker that
assigns one. CoreCLR draws the value from a per-thread xorshift generator, keeps 26 bits, and never
uses 0. The values are unspecified and differ between runs and runtimes.

A Wasm GC object has no address and no header the compiler doesn't declare. There is nothing to
hash it by, and no spare place to store a lazily assigned value.

## Options

1. **A hash field in every object.** Add an i32 to every class struct and fill it at allocation
   time or on first use. This is a layout change for every class, plus a store at every
   allocation or a lazy-fill branch at every read, for a value most objects never need. It also
   moves every field offset that native field projections and recorded layouts rely on.
2. **A host side table (chosen).** A JavaScript `WeakMap` keyed by the GC reference assigns a
   value on first request and returns it after that. Wasm GC references are valid `WeakMap` keys,
   and the entry dies with the object. `Monitor` already keeps its lock depth exactly this way
   (`standardwasm:threading`, `createMonitorHost`).

## Decision

- The compiler recognizes CoreLib's `System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(object)`
  by owner, name and signature (`static int (object)`). It replaces that body with one call to a
  function import `standardwasm:runtime` / `identityHash`, of type `(eqref) -> i32`. This is the
  same body-replacement pattern as `Debugger.IsAttached` (`RuntimeDebuggerWasm`). `Object.GetHashCode`
  keeps its CoreLib body, which calls it. `TryGetHashCode` and the worker are never reached.
- **Host contract.** `identityHash(null)` returns 0. For any other reference it returns the value
  stored for that reference, assigning one on first use. Values are positive 26-bit integers and
  never 0, the same range CoreCLR uses, drawn from a launch-scoped xorshift32 sequence. One module
  instance shares one table.
- The import is present only when reachable code calls `RuntimeHelpers.GetHashCode`, like the
  other host feature bits. A module without it needs no new import.
- **CLR difference, documented rather than approximated.** The values differ from CoreCLR's, as
  they already differ between CoreCLR runs. Programs can rely only on the identity contract, and
  that contract is kept exactly. Fixtures compare properties (stability, equality for one object,
  nonzero, distinct objects in a sample) instead of values.
- An eqref that isn't a managed object, such as an `i31ref` a host passed as `Object`, still gets a
  stable value. JavaScript can't use an `i31ref` as a `WeakMap` key, so the host keeps those in a
  separate `Map` keyed by their integer value. Equal `i31ref`s are the same reference in Wasm, so
  this preserves identity.

## Hosts

`scripts/identity-hash-host.mjs` exports `createIdentityHashHost()`. The launch host
(`demos/stage-74-executable-entry/resource-host.mjs`) and the Stage 505 runner supply it, and any
runner whose module imports it must pass it in. An instance that requests the import without it
fails at instantiation with the import's name, never with a silent stub.

## Verification

Stage 505 (with decision 0163). It checks:
- `RuntimeHelpers.GetHashCode` and `Object.GetHashCode` on the same object agree, are stable and
  nonzero
- null gives 0
- distinct objects get distinct values in a sample of 64
- a `Dictionary<object, int>` and a `HashSet<object>` keyed by identity behave as they do on the CLR
