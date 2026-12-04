# Stage 815 · Activator.CreateInstance(Type)

Run `npm run demo -- stage-815-runtime-activation` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge.

WinForms' startup creates type converters and editors from Type values. `TypeDescriptor` and
`ReflectTypeDescriptionProvider.CreateInstance` call `Activator.CreateInstance(Type)` (#232 row #253). CoreLib's internal
`CreateInstance(Type, bool, bool)` trapped at @0xC: its body runs `RuntimeType.CreateInstanceDefaultCtor` over the
runtime's method table, and a Type value here is a canonical descriptor.

[Decision 0228](../../docs/decisions/0228-runtime-default-activation.md) replaces that call with one module function. For
each descriptor the program publishes (typeof, attribute and generic arguments) that names a concrete class with a
parameterless constructor, it:
- checks `nonPublic` for a non-public constructor;
- allocates the class and runs the constructor;
- wraps a constructor exception in TargetInvocationException.

Like the CLR, it throws CoreLib's MissingMethodException, with the CLR's message, for an abstract class, an interface, a
class without a parameterless constructor, and a non-public constructor without `nonPublic`.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build:
- 12 value kernels must match and fire no trap. Six of them compare MissingMethodException and a hash of its message:
  abstract, nested abstract (`Outer+Inner`), interface, no parameterless constructor, a non-public constructor without
  the flag, and a catch as MissingMemberException.
- 2 `Trap*` kernels must trap with the named check trap: a value type (the CLR returns a boxed default) and a class only
  `GetType()` names.
