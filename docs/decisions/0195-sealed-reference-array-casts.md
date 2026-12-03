# 0195 · Casts to arrays of sealed reference classes

Status: proposed in #329 (Claude, swarm G7).

## Problem

`castclass` and `isinst` to a reference-element array `T[]` were -2 for every `T`. The census
reaches this shape in `SystemPens.FromSystemColor` and `SystemBrushes.FromSystemColor`, which
read a per-thread cache as `cache as Pen[]` / `Brush[]`, and in other casts to
`string[]`.

On the CLR a `T[]` cast is subject to array covariance (ECMA-335 I.8.7.1). A `U[]` is also a
`T[]` when `U` is a reference type assignable to `T`. Here every reference array is a Wasm
array of its registered vector type (`ObjectLayouts.RegisterArray`, one type per element
key). Those types are final and unrelated, so a `U[]` can't sit in a `T[]` slot. Covariant
views aren't representable, and admitting covariance needs a different array representation.

## Rule

When `T` is `string` or a sealed reference class (not an interface, value type, delegate or
array), `castclass T[]` and `isinst T[]` are an exact heap test against `T`'s registered vector:

- A sealed class has no subclasses, so `T[]` is the only array type covariance admits.
  Any non-null value that passes the CLR's test is a `T[]`.
- `RegisterArray` deduplicates by element key, so every `T[]` the module creates is that one vector
  type.
- Null passes `castclass` and gives null for `isinst`. A failed `castclass` raises
  `InvalidCastException`, as for class casts.

Every other `T[]` stays -2 at the cast. That covers unsealed classes (including `Attribute[]`,
which reflection fills covariantly), interfaces, `object[]`, value types and nested arrays.

**Clone of reference arrays.** Decision 0105's `Array.Clone` lowering (`array.new_default` plus
`array.copy` of the same vector) also admits vectors whose element is a reference type. Copying the
references into a new array of the same vector is the CLR's shallow `MemberwiseClone`. Value-element
vectors stay diagnosed, because their elements may be cells that would alias. With the cast above,
this covers `(string[])names.Clone()` in `DateTimeFormatInfo` (`get_MonthNames`, `get_DayNames`,
`GetMergedPatterns` and the abbreviated variants).

See [Stage 591](../../demos/stage-591-sealed-array-casts/README.md).
