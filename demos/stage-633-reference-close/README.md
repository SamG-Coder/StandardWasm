# Stage 633 · ReferenceForm's close

Stage 633 completes the reference interaction of Stages [631](../stage-631-reference-form-frame/README.md) and [632](../stage-632-reference-interaction/README.md) with [Stage 401's](../stage-401-winforms-startup-imports/README.md) third step. After typing "Ada" and clicking Apply, `WM_CLOSE` is posted to the form, which is destroyed, and the app exits (#329).

```
npm run demo -- stage-633-reference-close
```

## The real close

[capture.mjs](capture.mjs) runs on Windows only. It uses Stage 631's [frame-capture.mjs](../stage-631-reference-form-frame/frame-capture.mjs): the unchanged Stage 72 app runs on a private desktop that is never shown, in a kill-on-close job with a timeout.

The startup hook's close script records the three frames, then posts `WM_CLOSE` to the form. From then on, thread hooks log every message the form's six windows receive:
- sent messages, through `WH_CALLWNDPROC`;
- messages the loop retrieves, through `WH_GETMESSAGE`.

When the process exits, the hook writes the log and which windows still exist. The launcher reports the exit code.

Three runs must agree before [recorded/reference-close.win-x86.json](recorded/reference-close.win-x86.json) is written. `EM_GETSEL`'s `wParam` points into the app's stack, so it is written as 0.

Windows' close of the shown, active form, with nothing else to activate:
1. `WM_CLOSE` and `WM_UAHDESTROYWINDOW` to the form.
2. The hide: `WM_WINDOWPOSCHANGING` and `WM_WINDOWPOSCHANGED`.
3. The focused Apply button gets `WM_IME_SETCONTEXT(FALSE)` and `WM_IME_NOTIFY(IMN_CLOSESTATUSWINDOW)`. There is no `WM_KILLFOCUS`, `WM_NCACTIVATE`, `WM_ACTIVATE` or `WM_ACTIVATEAPP`.
4. `WM_DESTROY`, parents first, then `WM_NCDESTROY`, children first.
5. Exit code 0, with no window left.

## The fixture

The fixture is Stage 631's Win32 rebuild of ReferenceForm.
- **`Close`:** posts `WM_CLOSE`; `DefWindowProc` destroys the form. The form's `WM_DESTROY` posts `WM_QUIT`, as WinForms' application context ends the loop when the main form's handle goes. The loop runs until `WM_QUIT` and returns its exit code.
- **`Alive`:** reports which windows remain.
- **The log:** the window-lifetime messages each window receives, numbered as the recorded tree:
  - close and destroy: `WM_CLOSE`, `WM_UAHDESTROYWINDOW`, `WM_DESTROY` and `WM_NCDESTROY`;
  - the hide: `WM_WINDOWPOSCHANGING`, `WM_WINDOWPOSCHANGED` and `WM_SHOWWINDOW`;
  - activation: `WM_ACTIVATE`, `WM_NCACTIVATE` and `WM_ACTIVATEAPP`;
  - focus: `WM_SETFOCUS`, `WM_KILLFOCUS`, `WM_IME_SETCONTEXT` and `WM_IME_NOTIFY`.
  
  Messages the app sends itself are outside that set: WinForms' TextBox asks `EM_GETMODIFY` and `EM_GETSEL` on `WM_DESTROY`.

The oracle refuses to record unless the fixture's frames, its close log, its exit code and the windows left all equal the real app's. [verify.mjs](verify.mjs) checks them again. Edge must then reproduce all 14 operations.

## What the host lacked

**Destroying the active window while it is shown** ([decision 0210](../../docs/decisions/0210-reference-form-first-frame.md)). The host deactivated first, with `WM_NCACTIVATE`, `WM_ACTIVATE`, `WM_ACTIVATEAPP` and `WM_KILLFOCUS`, then hid the window. Stage 441 recorded that order for windows that were never shown.

A shown window is now hidden first. Its activation and focus are then cleared, and the focus window gets only `WM_IME_SETCONTEXT(FALSE)`. Another visible window that could take the activation remains a named error.

## Limitations

- **Same as Stages 631 and 632:** a Win32 stand-in for the app, and posted input.
- **One case:** only the closing of the app's single window was recorded.
