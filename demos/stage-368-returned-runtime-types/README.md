# Stage 368 · Returned runtime types

Run `npm run demo -- stage-368-returned-runtime-types` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library, bundled as the library, `System.Runtime` and the x86
CoreLib (#315, decision 0110). Its methods return `System.Type` values read from a static field
(`ldsfld; ret`), an argument (`ldarg.0; ret`), a local and an instance field. Each case compares
the returned reference with `typeof(...)` by `ReferenceEquals`, so only identity is under test:

- **StoredField, PassedArgument, Local, InstanceField:** the returned reference is the same object
  as the `typeof` result.
- **PassedNull:** a null argument comes back null.
- **DistinctTypes:** `typeof(int)` and `typeof(long)` stay distinct.
- **UpdatedField:** the getter returns the field's current value after it is reassigned to another
  type and then to null.
- **Chained:** a value passed through three Type-returning calls keeps its identity.

The oracle checks that `Stored` and `Pass` keep the exact IL shapes from the issue. Before decision
0110 each case except PassedNull was rejected as malformed (-1).
