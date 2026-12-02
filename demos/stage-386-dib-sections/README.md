# Stage 386 · DIB sections

Run `npm run demo -- stage-386-dib-sections`. You need Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge.

WinForms' `BufferedGraphicsContext` draws through a 32-bpp DIB section. To create one, it first
asks `GetDIBits` to describe a compatible bitmap, then calls `CreateDIBSection`. The Stage 401
app binds these before its first idle, so the browser host has to answer them as Windows does.

**How the host models it:** a DIB section's pixels live in guest memory at `*ppvBits`, in pages
the GDI host appends with `memory.grow` and reuses after `DeleteObject`. GDI draws through a
surface that reads and writes those pixels live, so:

- the guest sees GDI drawing in its memory at once;
- GDI sees the guest's direct writes;
- bottom-up DIBs keep their rows reversed in memory.

**Kernels.** Each one compares memory DCs on the x86 CLR with Edge (no window is shown), and none
ever mixes raw pointer values into its result:

- top-down and bottom-up sections, in `BI_RGB` and `BI_BITFIELDS`, read back through memory and
  through `GetPixel`
- `GetObject`:
  - `BITMAP`, where `bmBits` is the section pointer;
  - `DIBSECTION`, with the height reported positive and the masks only for `BI_BITFIELDS`;
  - the size query.
- the two-step `GetDIBits` format query on 32-bpp and 1-bpp compatible bitmaps
- a DIB section as a text target and a `BitBlt` source
- `GetNearestColor` on a 32-bpp DC, including `PALETTERGB`, `PALETTEINDEX` and an invalid DC
