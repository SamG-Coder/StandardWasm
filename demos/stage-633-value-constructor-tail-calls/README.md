# Stage 633 · Value constructor tail calls

Run `npm run demo -- stage-633-value-constructor-tail-calls` on Windows with the .NET 10 SDK, the x86 runtime, Node
and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

The first module from the native trapping WinForms build (140 MB, 687 traps) failed Wasm validation:
`Compiling function #449:"SuspendLayoutScope::.ctor" failed: return_call: tail call type error`. A build with
`FunctionNames.EmitNames` named the function.

`SuspendLayoutScope` is a value type. Its constructor ends with `_control?.SuspendLayout(); ret`. `BranchWasm`
emits a call that is directly followed by `ret` as `return_call` when the callee's IL result equals the caller's
(void and void here). A value constructor's Wasm function, however, returns its receiver's final aggregate, which
`Return` loads from local 0. So the tail call handed back the void callee's empty result where the struct was due,
and validation rejected it.

A value constructor now never tail-calls. The trailing call is an ordinary call, and `ret` returns the receiver.
Nothing else changes.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its
value for each kernel:
- **`SuspendLayoutScope`'s shape** on a control, on null, and nested;
- **an ordinary struct** whose constructor ends in a void call.
