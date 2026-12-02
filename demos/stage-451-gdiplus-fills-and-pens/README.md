# Stage 451 · GDI+ fills, pens, paths, gradients and antialiasing

Run `npm run demo -- stage-451-gdiplus-fills-and-pens` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0135](../../docs/decisions/0135-gdiplus-flat-api.md). The x86 CLR on
real GDI+ draws each kernel into a 32-bpp memory DC; no window is created. Edge runs the same
kernels through the browser host. Nine kernels must match bit for bit. Four are compared within
decision 0135's measured tolerances, which `verify.mjs` lists, and the runner prints how many
pixels differed. `DashedLine` must fail in the browser with the host error naming
`GdipDrawLine` and the dashed pen.

Bit-exact:
- Rectangle fills: integer, fractional and negative; translucent blending; `GdipFillRectanglesI`;
  world translate and scale; HighQuality pixel offset; GDI's `0x00RRGGBB` fast path
- Polygon fills: alternate and winding stars, rectangular polygons on the fast path, and a
  too-short point list
- Thin lines in every octant, half-way ties, fractional endpoints, zero-length lines, and
  rectangles with fractional or empty extents
- Translucent and brush-pen polylines
- Wide pens on rectangles and axis lines, including a world-unit pen under scaling
- Aliased ellipse and pie fills through `GdipAddPathArc`, `GdipStartPathFigure` and
  `GdipClosePathFigure`
- Antialiased rectangles and polygons
- Pen dash state: the style counts, custom arrays, invalid dashes, offset and alignment

Within tolerance:
- `LinearGradients`: horizontal, vertical and diagonal modes, translucent ends and a translated
  brush; also creation statuses
- `ArcStrokes`: thin strokes along Beziers
- `AntialiasedEllipse` and `AntialiasedStrokes`
