# Stage 677 · `Unsafe` calls from ordinary assemblies

Run `npm run demo -- stage-677-unsafe-memberrefs` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `System.Runtime.CompilerServices.Unsafe` bodies are `throw new PlatformNotSupportedException()`
placeholders that the JIT replaces. Only CoreLib's own calls (MethodDefs) were lowered. Another assembly
reaches `Unsafe` through a MemberRef, so its calls linked to the placeholders and threw at run time (#616).
That covers WinForms, System.Private.Windows.Core and System.Drawing.Common: about 380 `As` and `AsRef`
calls and a few `Add` calls.

MemberRef calls now get the same lowerings as CoreLib's own calls:

- **`AsRef<T>(ref readonly T)`:** passes the location through.
- **`As<TFrom, TTo>(ref TFrom)`:** passes the location through when both sides are one managed location:
  equal types, `int`/`uint` or `long`/`ulong`, with generic arguments resolved in the caller's context.
- **`Add` and `Subtract`:** with `int`, `nint` or `nuint` offsets, they move by elements (bytes for native
  views).
- **`IsAddressLessThan` and `IsAddressGreaterThan`:** compare locations.

Other forms stay as they were. `As<byte, T>` reinterprets storage, and `AsPointer` turns a managed reference
into a native address; neither has a representation yet.

The fixture is an ordinary net10.0 library:

- **AsRefWrites:** writes through `AsRef` into a local, an array element and a static field.
- **AsSameLocation:** int/uint and long/ulong reinterpretations.
- **GenericCalls:** `As<T, T>` and `AsRef` in generic methods, for `int` and `char`.
- **Offsets:** `Add` and `Subtract` over `int`, `long` and `char` arrays, with `int` and `nint` offsets.
- **AddressOrder:** the address comparisons.

All five match the x86 CLR in Edge. Built without this change, the page fails with the placeholder's
escaped managed exception.
