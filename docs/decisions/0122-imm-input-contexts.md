# 0122 · IMM32 input contexts

Status: proposed by lane E of #329 (#354), Stage 411. It builds on decisions 0083 and 0107 (typed
native imports, cross-assembly one-word values) and lane C's window state. Lane C and lane E agreed the
split on #329: lane E owns `imm-host.mjs` and only reads lane C's window state.

## Problem

WinForms reaches eight IMM32 entries, and they lower to typed imports since #346. A browser launch has
no Windows IME. The obvious shortcut, IMM "disabled" with NULL contexts, is not what Windows does for
real windows. On Windows 11, even after `ImmDisableIME(0)`, a real window gets a real input context.
Returning NULL would silently change what WinForms sees.

## Decision

`imm-host.mjs` reproduces a Windows GUI thread with the en-US layout and no active IME composition.
Stage 411 records every rule against Windows with hidden windows:

- **One thread default context.** It is created lazily, shared by every window, closed, with
  conversion mode 1 and sentence mode 8. Status setters store new values.
- **Associations** are per window. `ImmGetContext` returns the window's association, the default
  unless changed. `ImmAssociateContext` returns the previous context and accepts NULL.
- **Created contexts** start in the default state. `ImmDestroyContext` destroys them once, refuses the
  default without an error, and gives error 6 for anything else, NULL included.
- **Failure classes:**
  - an unissued context: error 6
  - a NULL context: failure with no error, outputs untouched
  - window 0: NULL with no error
  - a missing or destroyed window: NULL with error 1400

  Validity comes from `windows.hasWindow(hwnd)` at each call, so destruction needs no notification.
  Lane C's coming `onWindowDestroyed` hook can drop stale association entries later.
- **No composition.** `ImmNotifyIME(NI_COMPOSITIONSTR, CPS_COMPLETE | CPS_CANCEL)` succeeds, since no
  composition exists, and an undefined action fails with no error. The other defined actions (candidate
  windows, conversion, menus) and IME composition itself throw "not modelled".
- Context handles are opaque guest words in a range of their own, per launch.

## Limitations

- Only the en-US layout's initial conversion and sentence modes are reproduced. Another layout or an
  installed IME would start differently.
- A browser IME bridge (composition events to `WM_IME_*` messages and context state) is future work. It
  replaces the "not modelled" errors, not the rules above.
