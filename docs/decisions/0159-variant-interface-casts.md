# 0159 · Variant interface casts and dispatch

Status: accepted in #329 (Claude, lane A).

## Problem

The unchanged WinForms app stopped at `ConcurrentDictionary<TKey, TValue>.GrowTable` IL 0x3D
(System.Collections.Concurrent MethodDef 235): `castclass IEqualityComparer<TKey>` on the
`IEqualityComparer<string?>` that `NonRandomizedStringEqualityComparer.GetUnderlyingEqualityComparer()`
returns. `TKey` is a class there.

`IEqualityComparer<in T>` is contravariant. On the CLR the cast succeeds for any object that
implements `IEqualityComparer<X>` where `TKey` converts to `X`, not only for an exact
`IEqualityComparer<TKey>`. The compiler's run-time interface test was nominal, so it accepted a
variant slot with a reference argument only when the stack type proved the cast statically.
Otherwise it gave -2.

User-defined variant interfaces were worse. `RuntimeInterfaceTests.Bind` returned early for any
interface outside CoreLib, so it tested them nominally even when variance applied:
- `isinst IProducer<Animal>` on a `DogProducer : IProducer<Dog>` returned null where the CLR
  succeeds.
- `isinst IProducer<object[]>` compiled to a nominal test.

## Rule

**Matching.** `BundleConstraints.VariantSame` matches an implemented interface instance
`[owner, row, args…]` to a required one. They must have the same definition and arity. Each
argument must be either equal or a reference conversion in the declared direction:

| Slot | Required conversion |
|---|---|
| `out` | implemented → required |
| `in` | required → implemented |
| none | equal |

**Conversions** (`ReferenceConverts`):
- identity;
- to `Object`;
- class to a base class;
- class, interface or `String` to an interface it implements, itself variance-aware.

Value-type arguments never vary. Arrays, delegates and generic parameters as varying arguments
return -2.

**Casts.** `castclass` and `isinst` to an interface take the variant path in every assembly when
two conditions hold:
- a slot is variant and not exact under `HasExactMembership`;
- every such slot's argument is `Object`, `String`, or a non-array, non-delegate class or interface
  layout (`HasPlainVariantMembership`).

The run-time test then scans the final registry. A class matches when it implements the target
nominally or through `VariantSame`. A base class that matches still covers its subclasses.

Strings, primitive boxes and aggregate boxes are matched the same way, through
`BundleConstraints.Implements(…, variant: true)`. Enums implement only non-generic CoreLib
interfaces, so variance adds nothing for them. Any other variant target keeps the exact-stack rule,
which is a located -2 when the stack type does not prove the cast. That includes the synthesized
vector interfaces (`IEnumerable<T>` and the rest), because arrays implement those.

**Dispatch.** A call through a variant interface reaches classes that implement it only by
variance. The dispatcher therefore binds each such allocated class to its implementation of the
one variant-compatible interface instance it does implement.

That body's signature may differ from the slot's only by reference types:
- results flow out, so the body's result converts to the slot's;
- arguments flow in, so the slot's argument converts to the body's.

Wasm reference subtyping accepts that call unchanged: a class struct is a subtype of its base, and
interfaces, `Object` and `String` are `eqref`. These cases are located -2:
- several variant matches, because the CLR's choice among them is not modelled;
- a slot declared on a base interface of the receiver.

## Why it is exact

The CLR's cast (ECMA-335 II.8.7, I.8.7.1) succeeds exactly when the object's type implements an
interface that is variance-compatible with the target. The test enumerates every source that can
reach an interface-typed value:
- allocated classes, through the final registry;
- `String`;
- primitive, aggregate and enum boxes.

For each source it applies that relation with the conversions listed above. A conversion outside
that list is a -2 at compile time, never a nominal guess.

Dispatch runs the body the CLR runs for the one compatible instance. Generic variance never
changes object representation, so no argument or result needs converting.

## Evidence

Stage 541 is an ordinary net10.0 library run as the oracle on the x86 CLR. Node and Edge match it
for 13 kernels:
- GrowTable's shape: `castclass IEqualityComparer<TKey>` over an `IEqualityComparer<object>`, then
  `Equals` and `GetHashCode` through it;
- a failing `isinst` (null) and a failing `castclass` (`InvalidCastException`);
- `out` slots over a base class, an interface and `Object`, plus a narrowing that fails;
- `in` slots over a base class and an interface, plus a widening that fails;
- `String` to `IComparable<string>`;
- an exact match;
- an array argument, which stays a located -2.

The ConcurrentDictionary probe moves from `GrowTable` IL 0x3D to `EventProvider.WriteEvent`
IL 0x15 (CoreLib MethodDef 39647).
