# Stage 763 · BufferScope pins

Run `npm run demo -- stage-763-buffer-scope-pins` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. WinForms' startup reads window text through `PInvokeCore.GetWindowText` (System.Private.Windows.Core). It writes into a `BufferScope<char>` with `fixed (char* b = buffer)` and passes `b` through CsWin32's `PWSTR` to `GetWindowTextW`, which writes the text. The pin was a located -2 at IL 0x59.

`BufferScope<T>.GetPinnableReference()` is exactly `ldarg.0; ldfld _span; call MemoryMarshal.GetReference(Span<T>); ret`. `NativeSpanPins.LowerScopedBuffers` recognizes that body on the local's own type. The pin becomes a read of the `Span<char>` field followed by `NativeSpanPointer` with `CheckedReference`:

- **Native view.** The buffer starts as a `stackalloc` span. That view is pinned at its own linear-memory address, even when empty (`GetReference` semantics), so native writes land exactly where the CLR's do.
- **Managed view.** When a title is longer than the stack buffer, the buffer grows into an array. That view has no address the native code could write through, so the pin traps (`unreachable`) rather than lending a copy whose writes would be lost.

The fixture is an ordinary net10.0 library with the `BufferScope<T>` and `GetWindowText` shapes, and `ucrtbase!memcpy` standing in for `GetWindowTextW`. The x86 CLR runs it, and Edge must return the same values:

- **`StackBuffer`:** a 20-character title through the stack buffer.
- **`EmptyTitle`:** a zero-length title, returned without pinning.
- **`TrapRentedBuffer`:** a 300-character title. Edge must trap at the pin, while the CLR returns the text.

The real `BufferScope` rents from `ArrayPool<T>.Shared`. `SharedArrayPool.Rent`'s event-source branch (CoreLib IL 0x48) is an instruction trap in trapping builds (decision 0221), so the fixture allocates its larger array instead.
