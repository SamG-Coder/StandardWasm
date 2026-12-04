# Stage 667 · SendMessage's `ref TLParam` lent across a managed window procedure

Run `npm run demo -- stage-667-managed-lparam-lends` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is the managed-lend amendment of [decision 0186](../../docs/decisions/0186-pinned-scalar-parameters.md), from lane C2 of #329. CsWin32's `PInvokeCore.SendMessage<THwnd, TLParam>` is JIT'd early in WinForms startup. It pins `ref TLParam` and passes the address, as an `LPARAM`, to a managed overload. That overload runs `IHandle.Handle` and then the native `SendMessage`, whose window procedures can write through the `LPARAM` (`WM_GETMINMAXINFO`, `WM_NCCALCSIZE`).

The stub lends a shadow-stack copy of exactly one `TLParam` from the pointer load until the managed call returns, then writes it back. The lend is exact because of a rule checked at every call site. The argument must be `ldloca L` of a value-type local `L` of the calling frame, and three conditions must hold:
- `L`'s address is taken nowhere else, apart from `initobj`, a field read or a one-value field store, which leave no alias.
- Nothing between the argument and the call is a branch target.
- The call is in no protected region.

No managed code inside the call can then reach `L` except through the `LPARAM`, which points at the copy. Any other call site is a located -2 at the call, so the stub only runs with a proven exclusive local.

The fixture is an ordinary net10.0 library with the same stub shape. Its "window procedure" is managed code that writes through the `LPARAM`, or copies into it with `memcpy`. The x86 CLR runs it, and Edge must return the same values:

- **`WritesThroughLParam`:** field writes through the pointer during the call reach the caller's local.
- **`NativeCopyThroughLParam`:** a native copy into the pointer reaches it too.

These stay a located -2:

- **`RejectFieldArgument`:** `ref window.Bounds`, a class field that other code could reach during the call.
- **`RejectSecondAddress`:** a local whose address is also held in a pointer.
