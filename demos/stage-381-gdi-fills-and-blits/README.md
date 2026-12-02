# Stage 381 · GDI fills, blits, lines and pixels

Run `npm run demo -- stage-381-gdi-fills-and-blits` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Each kernel draws into a 32-bpp memory bitmap with real gdi32/user32 calls. It then returns an
FNV-1a hash of the GetDIBits pixels, including each pixel's high byte, mixed with the calls'
return values. The browser host must reproduce Windows bit for bit (tolerance 0). On a mismatch,
the runner saves both images in its evidence folder and lists the first differing pixels.

- FillRect with solid, stock, system color and `COLOR_* + 1` brushes; inverted rectangles, which
  FillRect normalizes; and the viewport origin
- PatBlt with PATCOPY, PATINVERT, DSTINVERT, BLACKNESS, WHITENESS, DPa and negative extents. A
  source ROP fails.
- BitBlt with SRCCOPY, SRCPAINT, SRCAND, SRCINVERT, NOTSRCCOPY, MERGECOPY and SRCERASE;
  overlapping copies within one bitmap; sources partly outside their bitmap; and destination
  clips and origins
- StretchBlt enlargements by integer factors
- Rectangle with pen and brush, null pen, null brush, inverted corners, degenerate sizes,
  R2_XORPEN, R2_NOT and window origins
- cosmetic lines in every octant and direction, including exact half-way ties drawn with XOR
- Polyline joins under XOR, FrameRect, SetPixel/GetPixel, a complex XOR clip region, DC_BRUSH and
  DC_PEN, and CreateBitmap initial bits

Geometric and styled pens, hatched brushes and shrinking or mirrored StretchBlt stay explicit
host errors naming the entry (decision 0112).
