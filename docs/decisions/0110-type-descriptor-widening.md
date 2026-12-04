# 0110 · Runtime descriptors widen to System.Type and Module

Status: proposed in #315 and #288 (Claude, lane B of #329).

Decision 0053 gives every nominal type one immutable Wasm GC descriptor, carried as `eqref`.
Decision 0059 adds canonical Module and Assembly descriptors. Linked `System.Type` and
`System.Reflection.Module` signatures keep the upstream class layout, which is a struct of its own.
Some internal slots switch to the descriptor when every write is known to supply one: parameters,
results, locals and instance fields. A value that crossed between the two representations any
other way was rejected as malformed IL (-1). Examples are a descriptor stored to a static field,
one returned through a `Type`-typed field, and `Module.op_Equality` on two descriptors.

## Representation

Each CoreLib class records the descriptor kind it can hold (`ObjectLayouts.DescriptorKind`):
`System.Type` and `System.Reflection.MemberInfo` hold Type descriptors, and
`System.Reflection.Module` holds Module descriptors. Such a class with no stored instance fields
uses `eqref`, as interfaces do (`ObjectLayouts.Representation`). CoreCLR's classes meet this
condition. Subclasses such as `RuntimeType`, `TypeInfo` and `RuntimeModule` keep their own structs,
which are `eqref` subtypes, so they still widen without a conversion.

Mono's `System.Type` stores `_impl`, so it keeps its struct and descriptors never widen to it. A
method that verifies only if a descriptor is accepted as that struct is valid IL that needs an
unsupported conversion. A verification-only probe finds such methods, and each is reported as -2
at its first failing instruction.

## Verification

Stack analysis first runs unchanged. The existing demand-driven specializations get first chance,
because some reflection members are implemented only on descriptors. If no demand applies and the
method fails as -1, the method is verified once more with a descriptor assignable to its class.
The descriptor is the runtime Type or Module object: widening keeps the same GC reference, so
`ReferenceEquals` and `typeof` identity match the CLR.

The narrowing direction is never inferred. In two cases a Type demand is refused
(`RuntimeTypeCalls.Refuse`) and the program is emitted again without it: a body must return a
demanded descriptor but returns a `Type`-class value, or a call passes a `Type`-class value to a
descriptor parameter. If a refused slot is demanded again, it is reported as -2.

## Guards

Once any method verifies only with widening, a class-typed value may hold a descriptor. The program
is emitted again, and every pass after that reports a located -2 for operations that need a real
subclass instance:

- virtual dispatch with a `Type`, `MemberInfo` or `Module` receiver, since a descriptor has no slot
  bodies (decision 0053's root `Object.ToString` on descriptors is unchanged)
- `castclass` and `isinst` from such a value to a subclass or an interface
- `Object.GetType` on such a value, since the CLR returns `RuntimeType`

Without these guards the dispatcher would reach `unreachable`, or a cast would give a wrong
negative. Programs that never widen are compiled exactly as before.

## Descriptor reads on class-typed values

The descriptor reads `Type.Name`, `Namespace`, `FullName`, `Module` and `Assembly`, and
`Module.Name` and `Assembly`, also accept a receiver of the matching class type. The name helpers
compare the receiver with each descriptor by `ref.eq`, and the module helpers read the descriptor
fields. These reads are exact only while every such value is a descriptor or null. The linker
therefore records the first such read and reports it as -2 if the program allocates any subclass of
those classes (`VirtualDispatch.AllocatesTypeSubclass`).

`Type.FullName` uses the display text, which is identical for a type without generic arguments:
nested types use `+` and arrays use `[]`. Amended by #580 (Stage 622): a generic type definition's
FullName has no parameter list (``System.Collections.Generic.List`1``), and a closed generic lists
each argument as `[ArgFullName, AssemblyDisplayName]`, as the CLR does. The display name comes from
the defining assembly's AssemblyDef: name, version and culture (`neutral` when empty). Its
`PublicKeyToken` is the reversed last eight bytes of the public key's SHA-1, or `null` without a
key. Arrays take their element's assembly. A FullName that still cannot be formatted is reported
as before: -2, or a per-type trap in trapping mode (decision 0196).

## Covariant reference-array views (#334)

The same verification-only probe also accepts a reference array viewed through a covariant array
type, such as `T[]` as `object[]` (ECMA-335 I.8.7.1). Wasm GC arrays with mutable elements are
invariant, and each reference array has its own array type, so the view has no representation.
A method that verifies only with that view is reported as -2 at its first failing instruction
instead of -1. Stage 396 covers this case.

## Generic slots keep the Type class (#232, Stage 882)

Amended by lane G (Claude), 2026-12-05, after the coordinator chose option A on #232: descriptor-capable `Type` slots
rather than canonical `RuntimeType` objects at the boundary. Canonical objects would leave two representations of one type
that every reference comparison would have to normalize. A missed one gives a silent identity mismatch.

`Dictionary<Type, …>` makes `ObjectEqualityComparer<Type>`. When a virtual call passed a descriptor to a linked `Type`
parameter, the descriptor demand (`RuntimeTypeCalls.RequireVirtualArgument`) gave the declaration and every target the
descriptor ABI. For a parameter declared as a generic parameter (`T`), that changes only the parameter. The body's `T`
locals, `ldobj`/`stobj`/`initobj !0` cells and `T` fields still resolve `T` to the `Type` class.
`ObjectEqualityComparer<T>.GetHashCode` then merges the parameter's address (a descriptor location) with its `T` local's
address (a `Type`-class location) at one branch target. That has no single representation (-2).

A virtual slot declared over a generic parameter (VAR or MVAR) therefore takes no descriptor demand. Its `T` slots all keep
the linked `Type` class. The class is descriptor-capable: it is a descriptor reference with no instance fields, sharing the
descriptor's `eqref`. The verifier's widening retry above admits the descriptor arguments and turns on the guards for
widened descriptors, so `Object`'s root slots on such a value dispatch through the descriptor arm (decision 0163). A
closed `Type` parameter keeps the descriptor ABI as before.

Stage 830's `constrained. !0` receiver lowering now also accepts an address that linking has already made a frame cell
(`LoadFrameLocation`). The value of that slot is read from the same cell.

Operations that need a real `Type` subclass instance stay diagnosed. One example is `Type.op_Equality`'s call to the virtual
`Type.Equals(Type)` for operands that are not `RuntimeType` (CoreLib MethodDef 2891, IL 0x20), a located -2. Stage 882 runs
`ObjectEqualityComparer<Type>` `Equals`/`GetHashCode`, `Dictionary<Type, int>`, plain `Type` locals and a generic `T` local
bound to `Type` against the x86 CLR in Edge.
