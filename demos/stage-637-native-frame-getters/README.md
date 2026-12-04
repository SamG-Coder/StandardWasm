# Stage 637 · Native-frame getters

To run it, use `npm run demo -- stage-637-native-frame-getters` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

The WinForms discovery build (#232) trapped several window methods at an `ldloca.s`, all with the same shape:
- **The pattern:** a struct local's address is passed to native code (`ldloca; conv.u; call PInvoke.GetWindowPlacement`). The local is then read through a property getter (`ldloca; call WINDOWPLACEMENT::get_showCmd`).
- **Affected methods:** `Form.UpdateWindowState` @54, `TextExtensions.MeasureText` @204 and `ContainerControl.GetFontAutoScaleDimensions` @169.

Once its address goes to native code, the local lives in a native frame slot. Decision 0158 lets such a slot lend its current value to one managed call (`BorrowNativeValue`). It refused when the slot's address had been converted to a pointer earlier: code running during the call could write the slot through that pointer, and the lent copy would miss the write.

## What changed

The borrow is now also exact when the callee is a getter of the local's own struct type whose whole body is `ldarg.0; ldfld F; ret`:
- **Why it is exact:** such a getter makes no call and stores nothing, so nothing runs during the borrow that could write the slot. The write-back stores the bytes the slot already holds.
- **Where it is proved:** `ScopedNativeReceivers.FindCalls` resolves the callee (including a MemberRef into another assembly, as WinForms' CsWin32 structs are) and proves the body. `NativeFrameWasm.BorrowIsExact` then skips its pointer-order checks for that call only: earlier pointer conversions, and loops or switches that could run a later one first.
- **What is still diagnosed (-2):**
  - a getter that computes or calls, such as `RECT.Size`, which builds a `Size`;
  - any other receiver call.

## Checks

The fixture is an ordinary net10.0 library with a second library holding a CsWin32-shaped struct. The pointer writers are managed `unsafe` methods; the local gets the same native frame slot as for a P/Invoke. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **Another assembly:** a getter on a struct from the second library, after `Fill(&placement)` (`Form.UpdateWindowState`'s shape).
- **Own getters:** an ordinary getter and a `readonly` getter.
- **Fresh reads:** getter reads after each of three pointer writes in a loop.
- **Mixed access:** a getter read, then an ordinary field store, then another getter read.
- **Computed getter:** `width * height`. It reported -2 until Stage 892 (decision 0236) gave members on a native local
  the slot's own address. It now matches the x86 CLR.
