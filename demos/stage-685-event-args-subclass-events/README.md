# Stage 685 · EventArgs subclass events

Run `npm run demo -- stage-685-event-args-subclass-events` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329). It checks [decision 0217](../../docs/decisions/0217-event-args-subclasses.md): a value typed `EventArgs` is `eqref`, so an instance of an EventArgs subclass passes through `EventHandler` events and `EventArgs` parameters unchanged, and handlers downcast it.

WinForms raises every paint, input and layout event this way. For example, `OnPaint(PaintEventArgs e)` raises `PaintEventHandler`, and `Form.WmClose` passes a `FormClosedEventArgs` to `OnClosed(EventArgs)`. Handlers that see `EventArgs` downcast with `(PaintEventArgs)e` or `e is MouseEventArgs m`.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) in the shape of a WinForms control:
- `MouseArgs` and `PaintArgs` derive from `EventArgs`, and `HandledMouseArgs` derives from `MouseArgs`. Each has its own fields.
- `Control` raises an `EventHandler` event and calls a protected virtual `OnChanged(EventArgs)`, which `Panel` overrides.

The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `RaiseEachSubclass` | one handler raised with each subclass and with `EventArgs.Empty`, telling them apart with `is` |
| `TwoHandlers` | a multicast event: an `is` handler and a `castclass` handler see the same instance |
| `WrongDowncast` | `(PaintArgs)e` on a `MouseArgs` throws `InvalidCastException` out of the handler |
| `HandlerWritesBack` | a handler sets a field through the downcast; the raiser sees it on the same instance (`ReferenceEquals`) |
| `VirtualOverrideDowncasts` | an `OnChanged(EventArgs)` override downcasts its argument |
| `FieldKeepsSubclass` | an `EventArgs`-typed field keeps the subclass, read back with `as` and `is` |
| `CastToEventArgs` | `(EventArgs)object` and `is EventArgs` on a subclass, `EventArgs.Empty`, a string and null |
| `CastToEventArgsFails` | `(EventArgs)` on a string throws `InvalidCastException` |
| `MarshaledArguments` | `Control.InvokeMarshaledCallbackDo`'s shape: an `EventHandler` raised with arguments cast back out of an `object[]` |

Before decision 0217, each kernel stopped at -2 where a subclass instance met an `EventArgs` slot.
