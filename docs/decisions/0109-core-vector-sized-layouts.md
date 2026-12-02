# 0109 · CoreLib vectors as sized layouts, not SIMD

Status: proposed in #329 lane A (Claude). The coordinator agreed on #273.

## Problem

CoreLib declares `System.Runtime.Intrinsics.Vector64<T>`, `Vector128<T>` and `Vector256<T>` with
`[StructLayout(LayoutKind.Sequential, Size = 8 / 16 / 32)]`. `ObjectLayouts.DefaultPacking` keeps
every explicit ClassSize diagnosed, because a size can change the CLR value's byte extent. So any
type with a vector-typed field was -2.

The unchanged WinForms app hit this in `SearchValues.Create(ReadOnlySpan<char>)`. There
`Any2CharPackedIgnoreCaseSearchValues` stores `IndexOfAnyAsciiSearcher.AsciiState`, whose `Bitmap`
is a `Vector256<byte>` (#232).

## Rule

This decision admits a sized layout. It does not add SIMD support.

- **Which types:** a sequential value type in CoreLib named `System.Runtime.Intrinsics.Vector64`1`,
  `Vector128`1` or `Vector256`1`. Its declared ClassSize is admitted only when it equals the natural
  size proven from its instance fields:
  - `Vector64<T>`: exactly one instance field of type `ulong`, so 8 bytes.
  - `Vector128<T>`: exactly two instance fields of type `Vector64<T>` (the same `T`), so 16 bytes.
  - `Vector256<T>`: exactly two instance fields of type `Vector128<T>`, so 32 bytes.
- **Effect:** such a type is laid out like any other value struct, as nested immutable GC structs.
  Copies, defaults, field loads and stores are exact, because the declared size adds no padding.
- **Still diagnosed:**
  - any other ClassSize or Pack, these names outside CoreLib, and a field shape that differs from
    the proof.
  - every vector *operation* that decision 0105 or Stage 323 does not already lower. A field's
    nested-struct value is not a decision 0105 SIMD value: assigning one to the other, or using a
    vector field in a SIMD operation, is a located -2.
- **Unchanged:** `Vector*.IsHardwareAccelerated` folds exactly as before (decision 0104), so no
  accelerated path starts compiling. Decision 0105's v128 representation and Stage 323's
  `Vector128<UInt16>` word keep their meaning.

`CoreVectorLayouts.ProvenSize` implements the proof in `AssemblyReader`. `ReadSizedShape` uses it
only when its caller has not already proven a size.

## Related access fix

`SearchValues<T>()` is `private protected` (FamANDAssem). A base-constructor call through a
generic instantiation, which is a MemberRef on a TypeSpec, never treated FamANDAssem as accessible
and failed with -6. It now takes the family-access path when the member is declared in the caller's
own assembly. That is family access restricted to the assembly, as ECMA-335 defines it.

## Evidence

[Stage 430](../../demos/stage-430-core-vector-layouts/README.md) compares vector fields in structs and
classes and the `private protected` generic base constructor with the x86 CLR in Node and Edge.
Byte-lane arithmetic and a vector field used in a SIMD operation stay -2.

In the WinForms entry, the whole-program stop moves past `SearchValues.Create` to `System.String::Insert` IL 0x3E, `ldflda _firstChar` on a fresh string (lane B, proposed decision 0111). A library that compiles every branch of `SearchValues.Create` next reaches `Any1SearchValues<T, TImpl>::.ctor` IL 0x0F, which is `ldobj` through `ReadOnlySpan<TImpl>`'s indexer (#273).
