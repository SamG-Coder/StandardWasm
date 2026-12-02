# Stage 474 · Native-int constructors

Run `npm run demo -- stage-474-native-int-statics` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Part of #329's sweep: valid IL must never be reported as malformed (-1).
`System.Threading.WaitHandle`'s static constructor, `InvalidHandle = new IntPtr(-1)`, was -1 at its
`stsfld`, and 8 reached methods in the Stage 117 census stopped there. Only the `IntPtr(long)`,
`UIntPtr(ulong)` and `void*` constructors were lowered to native-int scalars. `IntPtr(int)` stayed
an ordinary constructor that pushed the `IntPtr` struct, which doesn't match the field's
native-int storage.

With 4-byte native integers (decision 0044), the CoreLib bodies of `IntPtr(int)` and
`UIntPtr(uint)` store `conv.i` and `conv.u` of their argument. Both are exact widenings. They now
lower to that conversion, from a MemberRef in user code or from CoreLib's MethodDef, where the
original body is checked to have exactly that shape, as for the wide constructors.

The fixture is an ordinary net10.0 library whose static constructor initializes `IntPtr` and
`UIntPtr` fields from `int`, `uint` and `long` values. All three cases match the x86 CLR in Edge.
