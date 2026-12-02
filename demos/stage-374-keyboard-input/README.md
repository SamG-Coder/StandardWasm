# Stage 374 · Keyboard state, US layout and browser keyboard input

Run `npm run demo -- stage-374-keyboard-input` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86 with the US layout (`00000409`), run with `STANDARDWASM_RECORD_ORACLE=1`. The recording uses one hidden popup, only receiving the characters TranslateMessage posts, plus `SetKeyboardState`, which changes only the calling thread's state. It synthesizes no real input.

The fixture declares these entries with WinForms' CsWin32 shapes, so they lower through the typed native import table ([decision 0107](../../docs/decisions/0107-win32-value-words.md)):
- `SetKeyboardState(byte*)` and `GetKeyboardState(byte*)`, with the buffer from `stackalloc`
- `GetKeyState(int) -> short`
- `MapVirtualKeyW(uint, MAP_VIRTUAL_KEY_TYPE)`

The host side is `keyboard-layout.mjs` and `keyboard-input.mjs`. The US layout table there is written from the published layout, not copied from the recording, so the recording checks it independently.

Edge replays the 408 recorded operations:
- **MapVirtualKeyW** for 94 keys: the virtual key to scan code, the scan code back (generic modifiers, navigation keys for shared keypad codes, `VK_OEM_2` for the keypad divide, right Shift to `VK_SHIFT`), and the virtual key to its unshifted character.
- **Key state** under eight modifier states (none, Shift, Caps Lock, Caps+Shift, Ctrl, Ctrl+Shift, Num Lock, Alt): `SetKeyboardState` results, `GetKeyState` (a down key reads negative, a toggled key has bit 0) and `GetKeyboardState`.
- **TranslateMessage** for 36 keys under each state:
  - Shifted digits and OEM symbols, with Caps Lock affecting letters only.
  - Ctrl control characters, such as Ctrl+Enter = LF, Ctrl+Backspace = DEL, Ctrl+Shift+2 = NUL and Ctrl+Shift+6 = RS.
  - Keypad digits translate regardless of Num Lock, but not with Shift or Alt.
  - Alt keys post `WM_SYSCHAR`.

The page then receives real key presses through Playwright, and the guest drains its queue like a pump, translating each key down. The 24 messages must follow Microsoft's documented keystroke `lParam` layout (repeat count, scan code from the recording, extended bit, Alt context bit, previous-state and transition bits), across Shift+A, an extended arrow, Alt+F (`WM_SYS*`), Caps Lock and an auto-repeat.

Two Windows rules shape the host:
- **Separate input queue.** Keystrokes wait in a separate input queue that is read after posted messages, so a `WM_CHAR` posted by TranslateMessage arrives before a key release that is already queued.
- **Thread key state.** The thread key state (what GetKeyState and TranslateMessage read) changes as each key message is *retrieved*, while the physical state decides the message form.

Not covered yet:
- `GetAsyncKeyState`, other keyboard layouts, dead keys, Alt+keypad character entry, and Alt combined with Shift or Ctrl. Each is an explicit host diagnostic until covered.
- Keystroke sequences have no live Windows trace, because recording one would need synthesized desktop input, which the owner's direction rules out.
