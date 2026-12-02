# Stage 384 · uxtheme parts

Run `npm run demo -- stage-384-uxtheme-parts` on Windows. You need the .NET 10 SDK, the x86
runtime and Microsoft Edge, and must have run `npm test` first. To use an existing compiler,
point `STANDARDWASM_COMPILER_PATH` at it.

WinForms draws themed buttons, check boxes, radio buttons and group boxes through uxtheme. The
kernels open the BUTTON theme class with `OpenThemeData(NULL, ...)`, so no window is created.
They draw with `DrawThemeBackground` into 32-bpp memory bitmaps over a varying, partly
translucent backdrop. Each kernel's result is the pixel hash (alpha included) mixed with every
HRESULT, rectangle and flag, and Edge must match Windows bit for bit. The kernels cover:

- push buttons in all six states, from 120x17 down to sizes smaller than the sizing margins
- all 20 check-box and 8 radio-button states at their true size, centred in larger rectangles
  and shrunk into smaller ones
- tiled, border-only group box frames
- the clip-rectangle argument, the DC's clip region and its viewport origin
- the theme at 144 DPI (`OpenThemeDataForDpi`), where check boxes and radio buttons draw their 20×20
  glyph when it fits and the 96-DPI glyph when it does not
- `IsThemePartDefined`, `IsThemeBackgroundPartiallyTransparent`, `GetThemeColor` (including
  unsupported properties), `GetThemeBackgroundContentRect`, `GetThemeAppProperties`,
  `GetCurrentThemeName` (including a short buffer) and `CloseThemeData`

Two kernels deliberately differ in the browser, and `verify.mjs` states the browser value:

- `IsAppThemed` is FALSE in the console oracle. The browser launch models the Common Controls 6
  context that `EnableVisualStyles` creates, so it reports TRUE.
- `DrawThemeParentBackground` raises a located EntryPointNotFoundException. It needs lane C's
  parent-window painting.

The host draws from `demos/stage-74-executable-entry/uxtheme-aero.json`.
`dotnet run --project tools/GdiThemes -- <file>` regenerates it, and fails if the drawing model
of decision 0125 no longer holds on the machine.
