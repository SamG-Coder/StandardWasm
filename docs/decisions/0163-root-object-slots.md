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
- **Type descriptors.** Only `ToString` has a descriptor arm, the display name from decision 0053.
  When a program holds `Type` descriptors, a root `Equals` or `GetHashCode` site is a located -2.
  A descriptor never falls through to the dispatcher's trap unannounced.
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
  `Assembly` values stay -2, as for `ToString`.
- Collections through generic types whose locals aren't resolved yet (`HashSet<int>`,
  `Dictionary<object, int>` as fixture locals, decision 0104) remain separate blockers.

## Verification

`npm run demo -- stage-680-root-object-slots --no-rebuild` with `STANDARDWASM_COMPILER_PATH` set to a native
build. It runs 18 kernels against the x86 CLR 10.0.10 in Edge:
- identity-hash properties (decision 0162)
- `Equals`, `GetHashCode` and `ToString` through `Object` receivers on plain, overriding, string,
  boxed `int` and array values
- exact `String.GetHashCode` values for empty, odd, even and non-ASCII strings, compared with
  CoreLib's `Marvin.ComputeHash32` under the runner's fixed seed
