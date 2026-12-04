# Stage 810 · Delegate.DynamicInvoke

Run `npm run demo -- stage-810-delegate-dynamic-invoke` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

WinForms' startup paths call `Delegate.DynamicInvoke(object[])` (#232):
- `SystemEvents.InvokeMarshaledCallbacks` @0x5B, Stage 757's stop after Stage 802;
- `SystemEventInvokeInfo.InvokeCallback` @0xC;
- `Control.InvokeMarshaledCallbackDo` @0xEB.

A delegate here is an invocation list (decision 0092), not an instance of CoreLib's Delegate class, so CoreLib's
reflection body cannot run. [Decision 0227](../../docs/decisions/0227-delegate-dynamic-invoke.md) lowers the call to a
module helper that switches on the list's nominal delegate type. The helper checks the argument count and types, calls
every entry, returns the last result and wraps the target's exception in TargetInvocationException.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build:
- 13 value kernels must match and fire no trap;
- the 2 `Trap*` kernels must trap with a named check trap. The CLR converts their arguments (`Action<int>`) or rejects
  them with ArgumentException, and the helper does neither.

**Stage 757** now runs both of its posted callbacks. The x86 CLR (on a private desktop) and Edge both exit with 1101.
