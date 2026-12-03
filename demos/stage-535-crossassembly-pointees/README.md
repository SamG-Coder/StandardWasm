# Stage 535 · Pointers to value types from other assemblies

Run `npm run demo -- stage-535-crossassembly-pointees` on Windows with the .NET 10 SDK, the x86 runtime
and Microsoft Edge. Add `--no-rebuild` to reuse the last compiler build. Use `STANDARDWASM_COMPILER_PATH`
to test a specific compiler.

Lane E of #329 (decision 0178). WinForms declares its Win32 structs in System.Private.Windows.Core and
passes pointers to them from other assemblies. `AdjustWindowRectEx(RECT*, …)` is one of them. The
compiler now resolves such a pointee (a TypeRef) through the bundle and measures its layout in the
defining assembly. The pointer itself crosses unchanged as its address.

`Types/` defines `Rect` and `Counter`. `Fixture/Cases.cs` declares the P/Invokes and runs in two places:
- **Edge:** compiled with `CrossAssemblyTypes.dll` in the bundle and answered by the launch hosts
  through the production resource host.
- **Windows (x86 CLR):** `Oracle/` compiles the same `Cases.cs` against the real ole32, user32 and
  kernel32.

| Case | Windows x86 result |
| --- | --- |
| `GuidPointer` | `CoCreateGuid(Guid*)` returns S_OK and a version 4 GUID with the RFC 4122 variant. |
| `RectPointer` | `AdjustWindowRectEx(Rect*, WS_POPUP \| WS_BORDER, …)` returns TRUE and grows each edge by one pixel. |
| `CounterPointer` | `QueryPerformanceCounter(Counter*)` returns TRUE twice, and the second reading doesn't go back. |
| `LocalPointeeWithForeignField` | `AdjustWindowRectEx` through a fixture-local `Frame` whose only field is the other assembly's `Rect`: the same edges as `RectPointer`. |
| `FunctionPointerFieldFrame` | `AdjustWindowRectEx(&hooked.Bounds, …)` on a frame struct that also holds a function-pointer field. |

Lane C2 added the last two cases for WinForms' startup path:
- **`GetWindowPlacement`:** its `WINDOWPLACEMENT` lives beside the P/Invoke in System.Windows.Forms.Primitives, but holds `POINT` and `RECT` from System.Private.Windows.Core. A pointee defined in the P/Invoke's own assembly is now measured in the bundle, so its fields may come from other assemblies.
- **`NativeWindow.WindowClass.RegisterClass`:**
  - Its `WNDCLASSW` holds the `lpfnWndProc` function pointer, which a native layout now measures as a four-byte table index.
  - It sets a field of the struct before taking `&wndclass`. A field store through a nested `ldflda` (`s.Inner.F = value`) now also writes the native slot (#343).
