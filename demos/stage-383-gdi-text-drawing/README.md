# Stage 383 · GDI text drawing

Run `npm run demo -- stage-383-gdi-text-drawing` on Windows. You need the .NET 10 SDK, the x86
runtime and Microsoft Edge, and must have run `npm test` first. To use an existing compiler,
point `STANDARDWASM_COMPILER_PATH` at it and run `node demos/stage-383-gdi-text-drawing/verify.mjs`.

Each of the 14 kernels draws text into a 32-bpp memory bitmap; no window is shown. It returns a
hash of the GetDIBits pixels, mixed with every return value, rectangle, current position and
modified string. Edge must produce the same value as the x86 CLR running on Windows. Pixels match
at tolerance 0.

The kernels cover:

- `TextOutW` in Segoe UI 9 pt at the default quality, which is ClearType
- colored text over colored and dark destinations, and OPAQUE cells
- NONANTIALIASED, ANTIALIASED, CLEARTYPE, DRAFT and PROOF quality
- DEFAULT_GUI_FONT, Tahoma bold, Segoe UI italic (with overhang) and Segoe UI bold
- `SetTextAlign`: centre/baseline and right/bottom placement, and TA_UPDATECP
- `ExtTextOutW`: ETO_OPAQUE and ETO_CLIPPED, a fill with no text, and lpDx spacing
- clip regions with window and viewport origins, and the ROP2 mode that text ignores
- `DrawTextW`:
  - single-line placement, multiple lines and DT_NOCLIP
  - DT_CALCRECT and DT_WORDBREAK
  - end, path and word ellipses with DT_MODIFYSTRING
  - mnemonic prefixes, with DT_NOPREFIX, DT_HIDEPREFIX and DT_PREFIXONLY
- tab expansion, both with DT_TABSTOP and through `DrawTextExW` with margins
- underlined and struck-out fonts

The host draws glyphs from `demos/stage-74-executable-entry/gdi-glyphs.json`, which is coverage
that Windows produced. `dotnet run --project tools/GdiGlyphs -- <file>` regenerates it, and fails
if the rasterization model of decision 0117 no longer holds on the machine. A text run outside
the snapshot raises a located error instead of falling back to browser glyphs.
