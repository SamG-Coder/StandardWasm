# Stage 664 · Struct constructor arguments with a default temporary or a conditional value

Run `npm run demo -- stage-664-value-construction-arguments` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. Two device-context scopes on WinForms' form-creation path call a struct constructor on a pending address, with argument code that the address scan (`ValueOperands.LowerAddressUse`) rejected:

- **`ContainerControl.GetFontAutoScaleDimensions` @18:** `using CreateDcScope dc = new(default);` compiles to `ldloca dc; ldloca tmp; initobj HDC; ldloc tmp; call CreateDcScope::.ctor`. Zero-initializing another slot consumes its own address and leaves the stack as it was. It can't observe or write the pending location, so the scan now steps over it.
- **`DeviceContextHdcScope..ctor` @10:** `: this(context, applyGraphicsState ? All : None, saveHdcState)` computes one argument with `brtrue T; X; br M; T: Y; M:`. When each arm pushes exactly one value with no other effect, and only those two branches reach `T` and `M`, the scan treats the expression as one value.

The fixture is an ordinary net10.0 library. The x86 CLR runs it, and Edge must return the same values:

- **`DefaultArgumentConstruction`:** `new Scope(default)` in a `using`.
- **`ChainedConditional`:** both arms of a conditional argument in struct constructor chaining.
- **`CallArm`:** a conditional arm that calls a static method.
  - This was a located -2 until Stage 696 generalized the conditional scan: an arm may now hold any argument code the straight-line scan accepts.
  - A static call there can't reach the pending location, as in straight-line argument code: decision 0075 keeps every address of it inside the frame.
