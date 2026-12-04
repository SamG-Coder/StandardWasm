# Stage 757 · SystemEvents window

Run `npm run demo -- stage-757-system-events-window` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

WinForms subscribes to `Microsoft.Win32.SystemEvents` at startup. In .NET 10, `EnsureSystemEvents` always starts a
".NET SystemEvents" thread that creates and pumps a hidden broadcast window, and then waits for it. Single-threaded
Wasm can do neither. Decision 0219 replaces that one framework method body, matched by token and IL hash: the window
is created on the calling thread, and the browser's one message loop dispatches its messages.

[App](App/Program.cs) is a `[STAThread]` executable. It calls `SystemEvents.InvokeOnEventsThread` twice, which runs
`EnsureSystemEvents` (requiring a window handle) and posts a callback to the window each time. It then pumps its own
queue in a bounded loop, without `Sleep` or a wait handle. Its exit code is `1000 + callbacks`, where the first
callback adds 1 and the second 100.

- **The x86 CLR** runs the published apphost through [Stage 401](../stage-401-winforms-startup-imports/README.md)'s
  Capture launcher. That is a private `CreateDesktop` desktop, never switched to, inside a kill-on-close job with a
  timeout, so no window appears on the user's desktop. [NoHook](NoHook/StartupHook.cs) satisfies the launcher's
  startup-hook argument. The callbacks run on the ".NET SystemEvents" thread, and the exit code is 1101.
- **Edge** runs the same project through `scripts/winforms-traps.mjs --app`: the native trapping build, then the
  launcher's `?prebuilt` run. The callbacks run from the window procedure while the UI thread pumps. The exit code
  must equal the CLR's.

Status at the first push: the CLR side exits with 1101. In Edge the app runs past `EnsureSystemEvents`, then stops at
a located trap in `Dictionary<TKey,TValue>.TryGetValue` (`ldobj` through `FindValue`'s ref, #232, lane G). Until that
lands this stage fails with that trap. It is pushed because the trap is the next stop after the substitution.

The one observable difference, which this stage does not test: a handler without a `SynchronizationContext` sees the
UI thread as `Thread.CurrentThread` instead of the ".NET SystemEvents" thread.
