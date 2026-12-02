# 0141 · GDI palettes on true-color surfaces

Status: proposed by lane D2 of #329 (Claude), assigned by the coordinator. It builds on decision
0116 (the GDI host). The palette object shape is the one lane D chose on #329.

## Problem

The Stage 117 census reaches `SelectPalette`, `RealizePalette` and `GetPaletteEntries` in gdi32 and
`GdipCreateHalftonePalette` in GDI+. WinForms selects and realizes palettes around image drawing.
Before this decision the GDI host had only a stock `DEFAULT_PALETTE` placeholder.

## Decision

Palettes are gdi-host objects `{ kind: "palette", entries: Uint32Array }`, minted with the palette
tag (0x08). Each entry is a PALETTEENTRY value: red | green << 8 | blue << 16 | flags << 24.
- **The extension hook:** `createGdiHost({ extensions })` takes extensions, each
  `context => ({ Entry: fn })`, registered as `gdi32!Entry`. An extension may not redefine an
  entry. The context holds `mint`, `release`, `objectOf`, `dcOf`, `retain`, `guest`, `stock(index)`,
  `clrInvalid` and the tags. This is the shape lane D agreed on #329.
- **`gdi-palettes.mjs`:** the first extension. It holds `CreatePalette`, `GetPaletteEntries`,
  `SetPaletteEntries`, `GetNearestPaletteIndex`, `SelectPalette` (its own semantics, not
  gdi-host's `select()`), `RealizePalette` and `GetSystemPaletteEntries`. `resource-host.mjs`
  passes it in.
- **What stays in gdi-host:**
  - `GetObject`'s palette branch
  - `DEFAULT_PALETTE`'s measured entries
  - the deletion rule for selected palettes, since an extension cannot redefine `DeleteObject`
  - the `gdi.createPalette(values)` and `gdi.paletteEntries(handle)` exports
- **GDI+:** `GdipCreateHalftonePalette` lives in `gdiplus-images.mjs`. It mints a new palette from
  `gdiplus-halftone.mjs`, a snapshot of the 256 entries Windows GDI+ returns.

Every surface the browser host draws on is 32-bpp, so palettes never map pixels. They exist so
that the unchanged code's handle, selection, realization and lifetime calls behave as on a Windows
true-color device.

### Measured rules (Windows 11 x86, memory DCs, Stage 482)

- **DEFAULT_PALETTE:**
  - 20 entries: black, the dark and light system colors, and the four "magic" colors
    `C0DCC0`, `A6CAF0`, `FFFBF0` and `A0A0A4`.
  - `GetObject` reports 20 as a WORD.
  - Deleting it succeeds without effect, and `SetPaletteEntries` on it fails.
- **`CreatePalette`:** fails for any LOGPALETTE version other than 0x300, and for zero entries.
- **`GetPaletteEntries`:**
  - clamps the range to the palette
  - returns 0 when the start is past the end
  - returns the entry count when the buffer is null
- **`SetPaletteEntries`:** clamps the same way.
- **`GetNearestPaletteIndex`:** picks the first entry at the smallest squared RGB distance.
- **`SelectPalette`:** returns the previous palette. A handle that isn't a palette, including NULL,
  returns NULL and changes nothing.
- **`RealizePalette`:** returns 0 on a true-color DC.
- **`GetSystemPaletteEntries`:** returns 0, since the device has no palette.
- **`DeleteObject` on a selected palette:** fails, and the palette stays. This is unlike pens,
  brushes, fonts and bitmaps, which defer deletion. Once deselected, it deletes.
- **`GdipCreateHalftonePalette`:** returns a new 256-entry palette on every call. Each can be
  deleted once.

### Not measured

`RealizePalette` on an invalid DC returns `GDI_ERROR` here, after the documentation. Palette-based
devices (8-bpp displays) are out of scope, since the browser host has none.

## Verification

Stage 482 runs ordinary C# kernels against the real gdi32 and gdiplus on the x86 CLR, using
memory DCs only, and against the GDI host in Edge. All four kernels are bit-exact.
