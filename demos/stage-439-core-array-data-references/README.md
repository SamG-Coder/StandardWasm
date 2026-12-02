# Stage 439 · CoreLib's own array data references

Run `npm run demo -- stage-439-core-array-data-references` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

`MemoryMarshal.GetArrayDataReference<T>(T[])` is a JIT intrinsic: its CoreLib IL just calls itself.
The compiler already lowered calls to it from user code (a MemberRef), but CoreLib's own calls (a
MethodDef, inside generic methods such as `Array.Copy`, `Array.Fill`, `Array.Clear`,
`List<T>.ToArray` and the `ArrayPool` and `SpanHelpers` paths) compiled the self-call. Lane G's
#467 guard turned those into located diagnostics. The census counts 55 reached methods.

These calls now lower to the element-0 location of the array, null-checked but not bounds-checked
as on the CLR. `T` is resolved in the caller's generic context. `int`, `uint`, `long`, `ulong` and
`char` elements have a managed element location; other element types keep #467's located -2.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge
must return its value for each kernel: `Array.Copy` over `long[]` and `uint[]`, `Array.Fill` over
`char[]` and `int[]`, `Array.Clear(int[])` and `List<int>.ToArray()`.
