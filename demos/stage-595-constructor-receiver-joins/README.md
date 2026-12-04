# Stage 595 · Constructor receivers after a join

Run `npm run demo -- stage-595-constructor-receiver-joins` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the
last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build (#232, decisions 0180 and 0196) stopped at a -1 (malformed) in
WinForms' CsWin32 `Windows.Win32.Foundation.HandleRef<T>::.ctor` IL 0x1C. That constructor sets a
property after a conditional: `Handle = obj is null ? default : obj.Handle`. The constructor's
`this` (`ldarg.0`) is pushed before the branch and consumed by `call set_Handle` after the join.
`ValueOperands.LowerReceiver` binds a value constructor's receiver only to a straight-line consumer,
so the call saw the unbound `ConstructorAddress`. `StackDepths.CallShape` then reported a
mismatch, which is wrong for valid IL. It is now a located -2 (unsupported) at that call, so a
trapping build traps the constructor.

[Stage 706](../stage-706-generic-handle-references/README.md) then lowered it: the constructor's value is
lent as a cell to its own setter across a two-arm argument diamond, so AfterJoin now compiles and
matches the CLR.

Cases, an ordinary netstandard2.0 library built as C# 7.3:
- **StraightLine:** a struct constructor that assigns a field directly matches the x86 CLR in
  Edge.
- **AfterJoin:** `Value = source == null ? 0 : source.Value` in a struct constructor matches the
  x86 CLR in Edge. It was a -1 there before this stage, and a located -2 at `call set_Value` until
  Stage 706.
