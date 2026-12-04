# Stage 811 · Type.IsInterface on Type descriptors

Run `npm run demo -- stage-811-type-is-interface` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge.

WinForms' startup reaches `Type.get_IsInterface` (#232 row #520, first JIT #520) from
`TypeDescriptor.GetNodeForBaseType` and `ReflectTypeDescriptionProvider.GetIntrinsicTypeConverter`/`Editor`. CoreLib's
body is `this is RuntimeType rt ? rt.IsActualInterface : (GetAttributeFlagsImpl() & ClassSemanticsMask) == Interface`.
A Type value here is a canonical descriptor, not a RuntimeType instance, so the body trapped at its
`RuntimeType.get_IsActualInterface` call (@0xB).

The call now lowers to `RuntimeTypeIsInterface`, one more descriptor predicate beside `IsValueType` and `IsEnum`
(RuntimeTypePredicates). The module's table answers it from each descriptor's TypeDef flags:
- `TypeAttributes.Interface` (0x20);
- a closed generic answers with its definition's flags;
- arrays, primitive vectors and Object are classes.

A nominal receiver (a program-allocated Type subclass) still runs CoreLib's wrapper, as for `IsValueType`.

[Fixture](Fixture/Kernels.cs) kernels compare one bit per type with the x86 CLR in Node and Edge, as a trapping build
that fires no trap:
- type definitions: interfaces, classes, structs, enums, `Enum` and `ValueType`;
- generics: closed and open interfaces and classes;
- arrays and primitives;
- `GetType()` of boxed values, strings, lists and arrays;
- a `Type` parameter.
