# Stage 373 · Cross-assembly one-word values

Run `npm run demo -- stage-373-cross-assembly-words` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record them on Windows x86 (one hidden popup and one hidden child), run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture or library sources have since changed.

WinForms.Primitives declares its imm32 and comctl32 entries with `BOOL` and `HWND` from System.Private.Windows.Core, so the one-word values in its P/Invoke signatures are TypeRefs into another assembly. This stage reproduces that shape with two ordinary libraries:
- **Library A (`Words/WinWords`)** defines:
  - `HWND`, wrapping `void*` as WinForms' does
  - `BOOL` (`int`), `WPARAM` (`nuint`), `LPARAM` (`nint`) and `LRESULT` (`nint`)
  - `PCWSTR`, wrapping `char*`
- **Library B (`Fixture/CrossAssemblyWords`)** declares `IsWindow`, `GetParent` and `SendMessageW` with those types.

[Decision 0107](../../docs/decisions/0107-win32-value-words.md) resolves each TypeRef through the bundle to its defining TypeDef and applies the same one-word rule there. `GetParent` and `SendMessageW` become `native:USER32.dll` imports, and `IsWindow` still matches its dedicated binding. Edge replays the 9 recorded results: existence, parent and a window-procedure send for a popup, its child and an invalid handle, including `ERROR_INVALID_WINDOW_HANDLE`. A `char*` wrapper (`PCWSTR`) is checked to stay a located -2 at its P/Invoke.
