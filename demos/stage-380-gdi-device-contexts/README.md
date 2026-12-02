# Stage 380 · GDI device contexts and objects

Run `npm run demo -- stage-380-gdi-device-contexts` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test` has built the self-hosted compiler. Set
`STANDARDWASM_COMPILER_PATH` to test a specific compiler.

The fixture is an ordinary .NET Standard 2.0 library whose `[DllImport]`s call gdi32 and user32.
On the x86 CLR they reach the real Windows GDI, and every kernel's result is the oracle. In Edge,
the same DLL runs through the browser host's `gdi-host.mjs` registry (decision 0112) and must
return identical values. The kernels cover:

- a memory DC's type and default objects, and the stock objects' identities
- the 1x1 monochrome default bitmap, a selected 32-bpp bitmap, and a selected bitmap that can't
  be selected elsewhere
- pens and brushes from values and from LOGPEN/LOGBRUSH, GetObjectW round trips, and deferred
  deletion of selected objects. Stock objects ignore deletion.
- the DC brush and pen colors, system colors and system color brushes
- SaveDC/RestoreDC levels, relative and absolute restores, and the state they restore
- viewport, window and brush origins, MoveToEx and the MM_TEXT/GM_COMPATIBLE defaults
- region algebra (CombineRgn modes, boxes, hit tests, EqualRgn, OffsetRgn, SetRectRgn)
- clipping in device coordinates: IntersectClipRect, ExcludeClipRect, OffsetClipRgn,
  SelectClipRgn copying its region, ExtSelectClipRgn, GetClipRgn, GetClipBox and PtVisible
- CreateFontIndirectW and LOGFONTW round trips, GetTextFaceW, memory DC device caps, and calls
  on stale and null handles
- `gdi32!Ellipse`, which this milestone leaves unimplemented. The CLR draws, and the browser
  raises CoreLib's EntryPointNotFoundException naming the entry and DLL.

Character arguments are declared `ushort*` because the P/Invoke lowering does not yet admit
`char*` (decision 0083). `gdi-stage.mjs` is the shared runner for Stages 380–382, and the
`Oracle` project is their shared x86 oracle.
