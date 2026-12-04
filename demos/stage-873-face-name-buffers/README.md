# Stage 873 · Face-name buffers in struct locals

CsWin32's `LOGFONTW.lfFaceName` is `__char_32`, a C# `fixed char Value[32]`. Its span is
`AsSpan() => MemoryMarshal.CreateSpan(ref Value[0], 32)`. System.Drawing's `LOGFONT` exposes its own
`fixed char _lfFaceName[32]` the same way (#232). A managed struct's fixed buffer is per-element fields,
which can't back a span. Stage 892 (decision 0237) gives a span over a struct local only when the local
lives in a native frame slot, and that happened only when its address also went to native code.

**Char-buffer struct locals live in a native slot.** A local whose type is, or holds through nested
value fields, a fixed buffer of char now lives in a native frame slot whenever its address is taken
([NativeFrameWasm.cs](../../src/PortableCompiler/NativeFrameWasm.cs)).
- Every `ldloca` of it is the slot's own address. This happens even before decision 0158's borrowed
  copy, because members such as `AsSpan()` and `FaceName` return spans into their receiver, and a span
  over a copy would lose writes.
- A copy (`LOGFONTW copy = font`) is a copy of the slot's bytes, so each keeps its own name.
- A struct with no native layout (one that also holds references) stays managed.
- Parameters keep their previous behaviour, because a parameter's slot is filled at entry only from flat
  layouts and `LOGFONTW` isn't flat.

**`source.CopyTo(s.Member)`.** `"Segoe UI".AsSpan().CopyTo(font.lfFaceName)` takes its destination
from an argument-free member of another struct local
([SpanOperands.cs](../../src/PortableCompiler/SpanOperands.cs)). That member receives only `font`'s
address, so it can't replace the source span.

`Probe.All` runs:
- `FaceRoundTrip`: set, copy, rename the copy, read both.
- `DrawingFaceName` and `DrawingLocalSpan`: System.Drawing's span property.
- `BufferLocal`: the `__char_32` inline array as a local.
- `Truncated`: a 40-character name keeps 31 characters, and the other fields are unchanged.

None of them passes the address to native code. A decision 0180 trapping build runs `Probe.All` in Edge,
where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-873-face-name-buffers
```
