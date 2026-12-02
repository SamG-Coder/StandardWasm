# Stage 450 · GDI+ startup, graphics state, regions and clips

Run `npm run demo -- stage-450-gdiplus-graphics-state` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`. With `--no-rebuild`, the runner reuses the compiler
from `STANDARDWASM_COMPILER_PATH` or the last `npm test`.

Lane D2 of #329, [decision 0135](../../docs/decisions/0135-gdiplus-flat-api.md). An ordinary C#
library P/Invokes the `gdiplus.dll` flat API as System.Drawing.Common's interop does. Every kernel
draws through `GdipCreateFromHDC` into a 32-bpp memory DC; no window is created. The x86 CLR on
real GDI+ is the oracle. Edge runs the same compiled kernels against
`demos/stage-74-executable-entry/gdiplus-host.mjs` over lane D's `gdi-host.mjs`. All 10 kernels
must match bit for bit: their status codes, out values and GetDIBits pixels.

- `GdiplusNotInitialized` before startup and after the last shutdown; versions 1–3; the
  `SuppressBackgroundThread` output check
- Object lifetime statuses: null handles and out pointers, `UnitDisplay` pens, any path fill mode,
  and `OutOfMemory` for a null HDC
- Smoothing, pixel offset, interpolation, text hint and page unit setters and their normalized
  read-backs, DPI and `GdipGetNearestColor`
- Matrices, prepend and append translation, world-transform scale and translate, and
  `GdipIsMatrixEqual`
- `GdipSaveGraphics`/`GdipRestoreGraphics` nesting, drawing under the restored transform and clip
- The HDC snapshot at creation: later viewport and clip changes are ignored, and
  `GdipGetDC`/`GdipReleaseDC` with `ObjectBusy` while the DC is out
- Region algebra in all six combine modes: float bounds for single rectangles, pixel bounds for
  combined regions, negative extents, translation, and `GdipIsEmptyRegion`/`GdipIsInfiniteRegion`
- `GdipGetRegionHRgn` under world transforms, read back with `GetRgnBox`
- Clip rectangles and regions in every mode, `GdipGetClip` in world coordinates,
  `GdipTranslateClip`, `GdipGraphicsClear` (opaque, translucent and transparent), and page units

[entry-ranking.md](entry-ranking.md) ranks the 139 reached entries by dependents
(`tools/GdiPlusEntryRanking`).
`gdiplus-stage.mjs` is the shared runner for Stages 450–454.
- `Trace/` prints the values each kernel mixes (`Plus.Trace`) on the x86 CLR, to read a mismatch value by value.
