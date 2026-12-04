# Stage 696 · Branched constructor arguments

To run it, use `npm run demo -- stage-696-branched-constructor-arguments` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

The WinForms trapping build on the runs head still trapped two of the receiver-address rows from G4's startup trace (#232). Both build a struct in place: `ldloca s`, then the argument code, then `call S::.ctor`. `ValueOperands.LowerAddressUse` scans that argument code, and rejected:

- **`LayoutUtils.Stretch` @48 (`Size` ctor):** each argument is `(anchors & H) == H ? within.Width : stretch.Width`.
  - The condition is a two-operand compare branch (`beq`).
  - Each arm calls a getter on a parameter's address.
  - The scan accepted only `brtrue`/`brfalse` conditionals whose arms each push one constant or load.
- **`TableLayoutPanel.OnPaintBackground` @213 (`Rectangle` ctor):** the arguments include `strips[i].MinSize`, an `ldelema` of a struct array followed by a getter call. The scan had no rule for an element address.

## What changed (`ValueOperands.LowerAddressUse`)

- **Conditionals (a diamond):** `b<cond> T; X…; br M; T: Y…; M:` may now use any condition, including compare branches that consume two operands.
  - Each arm is scanned with the same rules as straight-line argument code, and must leave exactly one value.
  - Only the two branches may reach `T` and `M`, and neither is an exception-region boundary.
  - Arms may not nest, and the constructor call itself must follow the join.
- **Element addresses:** an `ldelema` over two temporaries (the array and the index) is a temporary operand for a later getter call or field read.
  - It addresses a heap element, never the pending frame slot.
  - Its null and index checks run in argument order, as on the CLR.

Nothing in an arm can reach the pending location. As in straight-line argument code, the scan stops at any use of that location's address, and decision 0075 keeps every other address of it inside the frame.

Stage 664's `RejectCallArm`, a conditional arm that calls a static method, is accepted for the same reason. It is now a case compared with the CLR, `CallArm`.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **`StretchAnchors` and `StretchClamped`:** `LayoutUtils.Stretch`'s shape over five anchor combinations, and a stretch that the clamps after the construction bound.
- **`StripCells`:** `OnPaintBackground`'s `new Rectangle(x, y, columns[i].MinSize, rows[j].MinSize)` over three cells.
- **`StripIndexChecked` and `StripNullArray`:** an out-of-range row index and a null column array. The exception comes from the element address, before the constructor runs, and the destination keeps its earlier value.
