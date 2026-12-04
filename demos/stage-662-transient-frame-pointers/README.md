# Stage 662 · Message-loop borrows of a native-frame MSG

Run `npm run demo -- stage-662-transient-frame-pointers` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is [decision 0215](../../docs/decisions/0215-transient-frame-pointers.md), from lane C2 of #329. WinForms' message loop (`Application.LightThreadContext.FPushMessageLoop`) keeps its `MSG` in a native frame slot, because `&msg` goes to `PeekMessage`, `GetMessage` and `DispatchMessage`. The same loop also passes `ref msg` to `PreTranslateMessage` and `TranslateMessage`. Decision 0158 lends the slot to each `ref` call as a copy, but rejected a borrow inside a loop with other pointers to the slot. So `Application.Run` trapped as soon as it pumped a message.

The fixture is an ordinary net10.0 library with the same loop shape. `memcpy` stands in for the message APIs: it fills the slot, as `PeekMessage` does, and reads it, as `DispatchMessage` does. A managed callee only tests the pointer, as `FContinueMessageLoop` does. Two managed `ref` callees filter and rewrite the message. The x86 CLR runs it against the real ucrtbase. Edge runs each kernel with `scripts/native-imports.mjs` as the registry and must return the CLR's values:

- **`MessageLoop`:** four queued messages. One is filtered, and the others are translated and dispatched.
- **`EmptyQueue`:** the loop body never runs.

These stay a located -2:

- **`RejectKeptPointer`:** a managed callee stores the pointer in a static, so a later borrow could leave it reading a stale slot.

Decision 0215's native-forwarder amendment adds two kernels, from WinForms' `ComponentManager.FPushMessageLoop` and `ComponentThreadContext.GetMessageLoopInternal`:

- **`NativeForwarderBorrow`:** `&msg` goes to a managed callee that keeps it, so not every pointer is transient. The `in msg` borrow reaches only a pin forwarder around memcpy, as CsWin32's `TranslateMessage(in MSG)` is, so no managed code runs during it and the borrow stays exact.
- **`ScopeOutParameter`:** a CsWin32-shaped `ComScope<T>` is filled through its `T**` conversion by a managed virtual out-parameter, and disposed through `(T**)this` in a `finally`.
