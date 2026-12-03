# Stage 580 · Init-only setters

Run `npm run demo -- stage-580-init-only-setters` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm group G5 of #329. C# 9 compiles an init-only setter (`{ get; init; }`) with the return type
`void modreq(System.Runtime.CompilerServices.IsExternalInit)`. The compiler accepted a return
modifier only for `ref readonly` returns (`modreq(InAttribute)` before a byref), so every call to an
init-only setter was a located -2 at the call. In the WinForms census these calls block CoreLib's
`DerivedFileStreamStrategy..ctor` (`FileStreamStrategy.set_IsDerived`) and System.Text.Json's
converter constructors (`JsonConverter.set_IsInternalConverter`, `set_IsValueType`,
`set_CanBePolymorphic` and others).

[Decision 0190](../../docs/decisions/0190-init-only-setters.md): the modifier only limits where C#
may call the setter, and the CLR calls it like any `void` method, so the return reads as `VOID`.
The fixture targets .NET Standard 2.0, which has no `IsExternalInit`. It declares its own internal
one, as such libraries do, and C# matches it by name. The compiler matches by name and namespace
too, from any assembly. Any other return modifier remains a located -2.

Cases:
- **ObjectInitializer:** `int` and `long` init setters from an object initializer.
- **ConstructorInit:** a `private init` setter assigned in a constructor, plus an initializer.
- **StringInit:** a reference-typed init setter, and the field initializer default.
- **BaseInitFromDerived:** a base class's `internal init` setter assigned from a derived class's
  constructor, which is the shape of CoreLib's `FileStreamStrategy.IsDerived`.

Before the change, a natively compiled `ObjectInitializer` stopped at IL 0x0009 (the first setter
call) with -2. All four cases now match the x86 CLR in Edge.
