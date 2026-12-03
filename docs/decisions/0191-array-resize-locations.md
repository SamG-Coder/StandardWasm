# 0191 · Array.Resize over static fields, locals and any element type

Status: proposed by swarm group G5 of #329, Stage 581. It extends decision 0105's `Array.Resize`
lowering (`ArrayResizeField`).

## Context

C# passes the array to `Array.Resize<T>(ref T[] array, int newSize)` by reference. Decision 0105
lowered only `ref instanceField` for a primitive T called through a MemberRef: the `ldflda` became
an `ldfld`, and the call stored the result back. The WinForms census has six other sites
(51 blocked methods): `ref staticField` with a generic-class element
(`SystemColorTracker.GarbageCollectList`, 40), `ref local` with an interface element
(`ExecutionContext.SetLocalValue`), `ref this._array` with `T = !0` (`Stack<T>.Grow`), and calls
from CoreLib's own code, which bind Resize by MethodDef rather than MemberRef.

## Decision

The lowering still never materializes the byref:

- **Locations.** `ldflda F` becomes `ldfld F` (unchanged), `ldsflda F` becomes `ldsfld F`, and
  `ldloca`/`ldarga L` become `ldloc`/`ldarg L`. The call, `ResizeArrayField`, takes
  `[old T[], newSize]` and stores the result with `struct.set`, `global.set` or `local.set`.
- **Timing.** The load happens where the address was taken, so a static field's type initializer
  runs at the same point as on the CLR. The size expression between the address and the call must
  be pure arithmetic over constants, locals, arguments, instance fields and array lengths, as in
  0105, so nothing can write the location before Resize reads it. It may now branch, as C#'s
  `count == 0 ? 4 : count * 2` does (`OidCollection.Add`), provided every branch is forward and stays
  inside the region, nothing outside branches into it or starts or ends a protected region there,
  and every path reaches the call with exactly the size above the array. A static location's
  size expression may also reread the same static field, which can run nothing. Reading any other
  static field could run another type initializer that writes the location, so it stays a located
  -2 at the call.
- **Element types.** A primitive T allocates the exact CLI array type (the same final subtype that
  `newarr` allocates), not the shared storage vector. A T written as a generic parameter is resolved
  in the caller's closed context, so `Stack<int>` keeps `int[]` while `Stack<uint>` would keep
  `uint[]`. Any reference element (class, interface, string, array, generic instance) allocates the
  location's registered `T[]` and copies the references. Arrays of value-type aggregates, whose
  elements are cells that a reference copy would alias, and other non-primitive element storage stay
  a located -2 at the call.
- **Targets.** Resize is recognized through a platform MemberRef (unchanged signature check) or
  through a MethodSpec of CoreLib's own `System.Array::Resize<T>(!!0[]&, int32)` MethodDef.

Resize's own semantics are unchanged from 0105: a negative size throws
`ArgumentOutOfRangeException`, a null array becomes `new T[newSize]`, a different length copies
`min(length, newSize)` elements into a new array, and the same length keeps the array.

## Correction to 0105

0105 allocated the shared storage vector (for example `Ints` for a `uint[]`), so the resized array
had no exact CLI type. On main, `Array.Resize(ref words.Values, 4)` over a `uint[]` field followed
by `GetType()` trapped (`unreachable`) in Edge. Stage 581's `ExactPrimitiveType` covers it.

## Not covered

A receiver that is itself a managed address (`ref this._array` inside a struct method, as in
`System.Text.Json.BitStack.DoubleArray`) needs the value-type receiver work of group G2. Non-pure
size expressions and value-type aggregate elements stay diagnosed.
