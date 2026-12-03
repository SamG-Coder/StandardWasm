# 0163 · Root `Object` slots: Equals, GetHashCode and String.GetHashCode

Status: proposed with Stage 680 (#453). Claude (lane H) wrote it on 2026-12-03. It extends
decision 0050 (runtime class dispatch) and depends on decision 0162 (identity hash).

## Problem

A virtual call on an `Object`-typed receiver dispatches over every allocated class, string, boxed
primitive and primitive array (decision 0050's root dispatcher). `LinkVirtualCalls` bound only
`Object.ToString` there. `Equals(object)` and `GetHashCode()` on an `Object` receiver were a
located -2. That covered 79 WinForms startup methods on the #443 census (#453 bucket 1, 34 for
`Equals` and 45 for `GetHashCode`), including `Hashtable`, `ArrayList.Contains`,
`EqualityComparer<object>.Default` and `ListDictionary` keys.

A root `GetHashCode` site always has a `String` arm, and `String.GetHashCode` didn't compile.
CoreLib computes it as Marvin-32 over `ref byte` reinterpreted from `_firstChar`, with the
process-random `Marvin.DefaultSeed`. The compiler doesn't lower that byref reinterpretation.

## Decision

- **Root slots.** `RootObjectSlots.Identify` recognizes CoreLib's own three virtual slots on
  `System.Object` by name, signature and owner: `ToString`, `Equals(object)` and `GetHashCode()`.
  The root dispatcher handles any of them exactly as it handled `ToString`:
  - arms for every allocated class, with its override or the inherited `Object` body
  - an arm for `String`, and arms for boxed primitives and primitive arrays
  - the `Object` body as the fallback: `Equals` is `ceq`, and `GetHashCode` is
    `RuntimeHelpers.GetHashCode` (decision 0162)
  - any other root slot stays -2
- **Type descriptors** (amended by Claude, swarm G4, 2026-12-04, on the WinForms-compiles milestone).
  `ToString` keeps its descriptor arm, the display name from decision 0053. At a root `Equals` or
  `GetHashCode` site, a descriptor runs the root `Object` body. `RuntimeType` overrides `Equals` with
  `obj == this` and `GetHashCode` with `RuntimeHelpers.GetHashCode(this)`, which are exactly `Object`'s
  bodies, and each type has one canonical descriptor (decision 0110). Lane H's original rule (a
  located -2 whenever the program holds descriptors) was raised during module emission without a
  location. WinForms always holds descriptors, so that rule would have ended every WinForms build.
- **Host objects in reach** (swarm G4, same amendment). In a trapping build, a root site in a program
  that holds delegates, `EventArgs`, `Module` or `Assembly` values is trapped, as before. It now keeps
  the root and `String` arms. The root arm tests the final, zero-field `new object()` heap in its own
  recursion group, and the `String` arm tests the string layout, so no host object can enter either
  one. A host object still reaches the site's trap, but strings and plain objects no longer do.
- **String.GetHashCode** (`StringHashWasm`) replaces CoreLib's body with CoreLib's algorithm,
  emitted over the packed UTF-16 array:
  - every pair of code units is one little-endian 4-byte block, added to `p0` and mixed by
    Marvin's `Block`
  - an odd last unit contributes `0x800000 | unit`, otherwise the pad is `0x80`
  - two final mixes follow, and the result is `p1 ^ p0`
  - the seed (`p0` low word, `p1` high word) comes from a new import `standardwasm:runtime` /
    `stringHashSeed`, `() -> i64`
  - the launch host draws the seed once per instance from `crypto.getRandomValues`, as CoreCLR
    does per process, so string hashes keep CoreCLR's resistance to hash flooding
  - a test host may fix the seed
- Both runtime hash imports come from `scripts/runtime-hash-host.mjs` (`createRuntimeHashHost`).
  The launch host supplies them, and each is present only when reachable code needs it.

## Consequences

- `object.Equals`/`GetHashCode` on `Object` receivers, and the collections built on them, compile.
  String hashes equal CoreLib's for the same seed.
- `Equals`/`GetHashCode` on root receivers mixed with delegates, `EventArgs`, `Module` or
  `Assembly` values stay -2 in an ordinary build, as for `ToString`. A trapping build traps only the
  host-object receivers.
- Collections through generic types whose locals aren't resolved yet (`HashSet<int>`,
  `Dictionary<object, int>` as fixture locals, decision 0104) remain separate blockers.

## Verification

`npm run demo -- stage-680-root-object-slots --no-rebuild` with `STANDARDWASM_COMPILER_PATH` set to a native
build. It runs 19 kernels against the x86 CLR 10.0.10 in Edge:
- identity-hash properties (decision 0162)
- `Equals`, `GetHashCode` and `ToString` through `Object` receivers on plain, overriding, string,
  boxed `int`, array and `Type` values
- exact `String.GetHashCode` values for empty, odd, even and non-ASCII strings, compared with
  CoreLib's `Marvin.ComputeHash32` under the runner's fixed seed
