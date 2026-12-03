# Stage 543 · Type constructor constraints

Run `npm run demo -- stage-543-type-constructor-constraints` on Windows with the .NET 10 SDK, the x86 runtime,
Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively
and set `STANDARDWASM_COMPILER_PATH`.

Group "other" of the WinForms census (#329) included 20 `Interop/Crypt32` and `SafeCertContextHandle` methods
that stopped at a generic class whose type parameter carries `new()`. `SafeHandleMarshaller<T>.ManagedToUnmanagedOut`
is declared `where T : SafeHandle, new()`. The compiler proved `new()` only for generic method arguments
(Stage 255). When it laid out a generic class instantiation (`BundleLayouts.ReserveNew`), it rejected any `new()`
parameter.

A class instantiation now proves the constraint the same way as a method specialization:
- a value type or `Object` satisfies it;
- a non-abstract class satisfies it when it declares a public parameterless instance constructor.

Anything else stays -2, as does an argument the layout cannot see as closed. `new T()` itself
(`Activator.CreateInstance<T>`) is not lowered by this stage.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return
its value for each kernel:
- `Out<FileHandle>`, which has SafeHandleMarshaller's constraints (`Handle, new()`), holding a value and holding
  nothing;
- `Slot<T>` over a struct, `Object` and `Int32`;
- classes with overloaded constructors and field initializers.
