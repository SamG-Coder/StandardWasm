# 0110 · Runtime type descriptors widen to System.Type

Status: proposed in #315 (Claude, lane B of #329).

Decision 0053 gives every nominal type one immutable Wasm GC descriptor, carried as `eqref`.
Linked `System.Type` signatures keep the upstream class layout, a struct of their own. Some
internal slots switch to the descriptor when every write is known to supply one: parameters,
results, locals and instance fields. A value that crosses between the two representations
any other way, such as a descriptor stored to a static field or returned through a
`Type`-typed field, was rejected as malformed IL (-1).

## Representation

A CoreLib `System.Type` or `System.Reflection.MemberInfo` class that stores no instance fields
uses `eqref`, as interfaces do (`ObjectLayouts.Representation`). CoreCLR's classes meet this
condition. Type subclasses such as `RuntimeType` and `TypeInfo` keep their own structs, which are
`eqref` subtypes, so they still widen to Type without a conversion. Mono's `System.Type` stores
`_impl`, so it keeps its struct and descriptors never widen to it. A method that verifies only if a
descriptor is accepted as that struct is valid IL that needs an unsupported conversion. It is
reported as -2 at its first failing instruction, found by a verification-only probe.

## Verification

Stack analysis first runs unchanged. The existing demand-driven specializations get first chance,
because reflection members such as `Type.Module` are implemented only on descriptors. If no demand
applies, and the method fails as -1, the method is verified once more with a descriptor assignable
to the linked Type class. The descriptor is the runtime Type object: widening keeps the same GC
reference, so `ReferenceEquals` and `typeof` identity match the CLR.

The narrowing direction is never inferred. If a body must return a demanded descriptor but returns
a `Type`-class value, or a call passes a `Type`-class value to a descriptor parameter, that demand
is refused (`RuntimeTypeCalls.Refuse`) and the program is emitted again without it. A refused slot
that is demanded again is reported as -2.

## Guards

Once any method verifies only with widening, a `Type`-class value may hold a descriptor. The program
is emitted again, and every pass after that reports a located -2 for operations that need a real
Type subclass instance:

- virtual dispatch with a `Type` or `MemberInfo` receiver, since a descriptor has no slot bodies
  (decision 0053's root `Object` members on descriptors are unchanged)
- `castclass` and `isinst` from such a value to a Type subclass or an interface
- `Object.GetType` on such a value, since the CLR returns `RuntimeType`

Without these guards the dispatcher would reach `unreachable`, or a cast would give a wrong
negative. Programs that never widen are compiled exactly as before.

## Follow-up

Lane B's #288 work moves members from these guards to descriptor implementations, for example
`Type.Name`, `Type.Module` and `Type.Equals`. That allows dispatch on a `Type` receiver to test for a
descriptor before it selects an allocated subclass.
