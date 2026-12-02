# Stage 480 · Icons and created cursors

Run `npm run demo -- stage-480-icons` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0139](../../docs/decisions/0139-icons.md). An ordinary C# library builds
icon and cursor images in memory, then calls user32's icon entries as WinForms does. It draws into
32-bpp memory DCs only, so no window opens. The x86 CLR on real user32/gdi32 is the oracle, and
Edge runs the same kernels against `icon-host.mjs` over lane D's GDI host. All seven kernels must
match bit for bit.

- `CreateIconFromResourceEx` for 1, 4, 8, 24 and 32-bpp images, with and without alpha, drawn with
  `DI_IMAGE` and `DI_MASK`
- `DrawIconEx(DI_NORMAL)` for alpha icons (premultiplied AlphaBlend) and AND/XOR icons, with 2×
  and anisotropic stretching, viewport origins and clip rectangles
- Cursor images with hotspots, drawn and destroyed with `DestroyCursor`
- Lifetime: double destroy (`ERROR_INVALID_CURSOR_HANDLE`), drawing a destroyed icon, shared
  system cursors that survive `DestroyCursor`/`DestroyIcon`, and `CopyImage` with and without
  `LR_COPYDELETEORG`
- `GdipCreateBitmapFromHICON`, which keeps the mask and drops the icon's alpha

- `GetIconInfo`'s 1-bpp mask and 32-bpp color bitmaps for alpha, indexed and cursor images
- 1-bpp bitmaps: `GetObject`, `GetDIBits` and their use as a BitBlt/StretchBlt source, with the
  destination's text and background colors
