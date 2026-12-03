# Stage 565 · Value receiver addresses in constructor arguments

Run `npm run demo -- stage-565-value-receiver-addresses` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

A value constructor or read-only value method called on a local's address (`ldloca; arguments; call`)
receives the local's current aggregate (decisions 0042 and 0049). The compiler proves that the address
goes nowhere else by scanning the straight-line argument code between the address and the call. That
scan used to reject any other address among the arguments. Two WinForms census sites stop there:

- `Lock.State.TryLockAfterSpinLoop` (43 blocked methods):
  `new State(Interlocked.Add(ref _state, State.Neg(4)))`. A class field's address goes to a static call.
- `ToolStripDropDownMenu.UpdateScrollButtonLocations` (13):
  `new Point(1, height - size.Height)`. Another local's address is the receiver of a cross-assembly
  getter.

The scan now treats such a nested address as a temporary operand. It may be the receiver or an argument
of a call that consumes only operands above the pending address, or an immediate field read. It can't be
the pending location's own address. That would let the argument code read or write the location before
the call takes its snapshot, so it stays diagnosed. A class field address can't alias a frame local.

All nine cases match the x86 CLR (10.0.10) in Edge 158:

- **EqualsOnLocal, OperatorOnParameterAddress, ConstructorParameterAddress, CallOnGenericClassField,
  SameAssemblyParameterAddresses, CopyOfReceiver:** the neighbouring receiver shapes from the census
  (`Size.Equals` on a local, `Counts.op_Equality`, `RECT(Size)`, `StrongBox<T>.Value`, `Rectangle(Point,
  Size)`, `this == other`). They already compiled and are kept as regression cases.
- **ConstructorArgumentAddress:** `new Spot(1, height - size.Height)` with a cross-assembly getter.
- **ConstructorArgumentFieldAddress:** `new Word(Interlocked.Add(ref _state, Word.Negate(4)))`.
- **RectangleFromPointAndSize:** the real `System.Drawing.Point`, `Size` and `Rectangle` in the
  `UpdateScrollButtonLocations` shape.

The last three return -2 on main. The real `Size.Equals(Size)` still stops: `Size` has a precise
(non-beforefieldinit) type initializer, and decision 0057 still diagnoses instance methods of precise value
types.
