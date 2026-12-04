# 0219 · Framework body substitution (SystemEvents' window thread)

Status: accepted (lane A, #329, WinForms-runs milestone #617)

## Context

G4's startup trace of the unchanged WinForms app shows `Thread.Initialize` and `Thread.StartCore` running after
`Main`. The caller is `Microsoft.Win32.SystemEvents.EnsureSystemEvents(bool)`, which runs at startup for every form
(WinForms subscribes to SystemEvents). In .NET 10 its body has no shared-thread branch. It always:

1. creates a `ManualResetEvent` (`s_eventWindowReadyEvent`);
2. starts a background thread named ".NET SystemEvents" running `WindowThreadProc`, which creates the hidden broadcast
   window (`Initialize`: `RegisterClassW`, `CreateWindowExW`), sets the event, and pumps that window's messages;
3. waits on the event, publishes `s_systemEvents`, and throws `ExternalException` if a handle is required but missing.

Single-threaded Wasm cannot start the thread, and running `WindowThreadProc` inline never returns, so `WaitOne`
would deadlock. A trap at `Thread.Start` would fail every SystemEvents subscription.

## Decision

**Body substitution.** `FrameworkBodies.Apply` runs on the compiler's own copy of each bundle image
(`BundleImages.Unpack`). An entry names one framework method by MethodDef row and name, plus the exact length and
FNV-1a hash of its original body (fat header, code and exception sections). The replacement is written in place only
when all of these match and it fits in the original's bytes. A different build of the method is left alone, so it
compiles from its own IL, located traps included, and is never silently replaced. The mechanism is general. Each
entry is one method of one framework build.

**The one entry so far.** `Microsoft.Win32.SystemEvents.EnsureSystemEvents(bool)` is MethodDef **0x06000051** in the
.NET 10.0.10 desktop runtime, a 208-byte body with FNV-1a **0xE226BF54** (identical in the x86 and x64 packs). The
replacement is 180 bytes. It uses only tokens and the locals signature (`object`, `bool`) of the original:

```
if (s_systemEvents != null) return;
lock (s_procLockObject) {
    if (s_systemEvents == null) {
        object events = new SystemEvents();
        try { ((SystemEvents)events).Initialize(); }               // the hidden window, on the calling thread
        catch (Exception) { ((SystemEvents)events).Dispose(); }    // as WindowThreadProc's handler and exit
        s_systemEvents = (SystemEvents)events;
        if (requireHandle && s_systemEvents._windowHandle == IntPtr.Zero)
            throw new ExternalException(SR.ErrorCreateSystemEvents);
    }
}
```

`s_eventWindowReadyEvent` is read only by `EnsureSystemEvents` and `WindowThreadProc`, which no longer runs. So the
replacement neither creates nor signals it. The browser's one message loop dispatches the window's messages, as it
does for every window on the UI thread.

## The one observable difference

A SystemEvents handler that subscribed without a `SynchronizationContext` runs on the UI thread instead of the
".NET SystemEvents" thread, so `Thread.CurrentThread` (and its name and ID) differs inside it. In single-threaded
Wasm no other thread exists to observe the difference. Handlers subscribed with a context are marshalled to that
context, as before.

Everything else stays the same:
- the events that are raised;
- the order of initialization and publication;
- the `ExternalException` when the window cannot be created;
- the `Dispose` when `Initialize` throws.

## Evidence

Stage 757 runs a `[STAThread]` executable that calls `SystemEvents.InvokeOnEventsThread` twice and pumps its queue.
- **On the x86 CLR,** run by Stage 401's Capture launcher on a private desktop that is never shown, it exits with
  1101.
- **In Edge,** the trapping build runs past `EnsureSystemEvents`.
