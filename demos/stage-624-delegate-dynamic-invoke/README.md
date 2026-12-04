# Stage 624 · Delegate DynamicInvoke

Run `npm run demo -- stage-624-delegate-dynamic-invoke` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

The native trapping WinForms build (#232) stopped at -1 at Microsoft.Win32.SystemEvents MethodDef 85 IL 0x5B. That
is `InvokeMarshaledCallbacks`, which calls a queued callback directly when it is an `EventHandler` and otherwise
calls `current.DynamicInvoke(Array.Empty<object>())`. A -1 means malformed IL, and it ends a trapping build.

`StackDepths.CallShape` compared the receiver, a delegate value, with `Delegate::DynamicInvoke`'s `this` parameter,
CoreLib's `System.Delegate` class layout. Delegates are compiler-owned references (`DelegateReference`,
`EventHandlerReference` and `DelegateShapes` keys), not instances of that class layout, so the two were not
assignable. Verified IL can pass a delegate only to `Delegate`, `MulticastDelegate` or `Object`, and `Object` is
already assignable. The call is therefore valid IL with an unsupported representation.

`DelegateAsClass` now reports it as a located -2, which a trapping build turns into a run-time trap (decision 0180).
Nothing approximates `DynamicInvoke`, which is reflection-based. Traps are per method, so the whole caller traps,
including its `EventHandler` fast path.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle:
- **`DirectInvocation`** calls an `Action` and an `EventHandler` directly, and must match the CLR in Node and Edge.
- **`ThroughDynamicInvoke` and `EventHandlerThroughInvoke`** reach SystemEvents' shape. Until Stage 810 they were
  `Reject*` kernels, which had to be a located -2 naming `Kernels::Invoke` at its `DynamicInvoke` site.
  [Stage 810](../stage-810-delegate-dynamic-invoke/README.md) (decision 0227) lowers `Delegate.DynamicInvoke` over
  invocation lists, so both now compile and must match the CLR in Node and Edge.
