# 0194 · Whole-receiver stores, char element addresses and casts to System.Array

Status: proposed in #329 (Claude, swarm G7).

## Problem

The WinForms census (#329) puts three G7 shapes in methods the reference app reaches:

1. `this = value` in a struct constructor: `ldarg.0; ...; stobj S`, for example
   `Guid::.ctor(string)` at IL 0x29.
2. `ldelema char` (`String.Trim`, `StringBuilder.Append`, `IdnMapping`), which was -2 for
   every element type except int/uint, long/ulong, byte/bool, value types and `object`.
3. `isinst`/`castclass System.Array` (`NetEventSource.Format` IL 0x11). This one compiled, but
   wrongly: the cast is a `ref.test` against the struct type of the `System.Array` class
   layout, and no CLR array is an instance of it. Every array failed the test, so `o is Array` was
   always false. That is a silent miscompile.

## Rule

**Whole-receiver store.** [Decision 0042](0042-value-type-construction.md) compiles a value
constructor as `(S this, args) -> S`. Its `ldarg.0` is the verifier's `ConstructorAddress`,
which never escapes. A `stobj S` whose address is that `ConstructorAddress`, with
`S` equal to the constructor's own receiver type, replaces the receiver (local 0) with the
stored value. The store goes through the ordinary local-store path, so frame cells and inline
storage are respected. A null value is the all-zero default, as for `initobj`. The address
operand is 0042's unused i32 placeholder. The store touches no linear memory, so it adds no
memory import.

The CLR copies the value through the address. Here the receiver aggregate is replaced, and the
location changes only when the constructor returns, as 0042 specifies. An exception after the
store and before the return already has the semantics 0042 describes. Nothing else holds the
address, so no reader can observe a partial copy.

**Char element addresses.** `ldelema char` and `ldelema uint16` give a `CharacterLocation`
cell over the `Chars` vector, which also stores `char[]` and `ushort[]`. That cell admits only
`ldind.u2` and `stind.i2`, so reads zero-extend exactly as the CLR's `char&` and `ushort&`
loads do. `ldelema int16` shares the vector but needs `ldind.i2` sign extension. It stays
diagnosed, as `sbyte` does over `Bytes`.

**Casts to System.Array.** `castclass` and `isinst` to the `System.Array` class are now -2 at the
cast. Arrays aren't assignable to `Array`-typed slots in the verifier either, so the only value
an `Array`-typed slot ever held was null. Admitting the cast needs an array-aware
representation for `Array`-typed values (an `eqref` over every vector kind) and array-aware
`Array` members. That is follow-up work.

## Not covered

- `Guid::.ctor(string)` itself still stops earlier, at `ldloca.s 0` (IL 0x19), which passes the
  `ref struct GuidResult` to `TryParseGuid` by reference (group G1). The census attributed it to the
  `stobj` because `ManagedObjectCopy` scans past the `ToGuid` call to the next `ldobj`/`stobj`.
- `ldelema` of reference element types other than `object` (`string[]`, `WeakReference<T>[]`):
  indirect loads and stores through an element cell assume the `object[]` vector today.
- `isinst ICollection`, `IList` and the generic collection interfaces on values that may be
  arrays. These already return -2: `RuntimeInterfaceTests` has no array matcher, and interface
  dispatch on an array receiver has no `SZArrayHelper` lowering.

See [Stage 590](../../demos/stage-590-casts-and-value-stores/README.md).
