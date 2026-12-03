# 0207 · GDI+ reads guest IStreams through their vtables

Status: proposed by lane C2 of #329 (#448 phase 3). Stage 518 covers it. It builds on decision 0148 item 3 (the
host calls guest vtable slots through `standardwasm:callback:<abi>` dispatchers) and decision 0146 (lane D2's
PNG/BMP codecs).

## Problem

`Image.FromStream` hands GDI+ a COM `IStream` that the program implements: WinForms' managed stream wrapper,
reached through ComWrappers. Its vtable slots are `[UnmanagedCallersOnly]` statics. The GDI+ host decoded only
streams it had made itself (`SHCreateMemStream`); any other stream was a named error.

## Decision

1. **Read through the vtable.** `gdiplus-codecs.mjs` reads a stream that is not a host memory stream with the
   guest callbacks `createGdiplusHost({ callbacks })` now receives. The launch host (`resource-host.mjs`) and lane
   D's GDI+ stage runner pass them in and bind them after instantiation.
2. **Windows' order.** Stage 518 recorded what Windows' GDI+ calls on such a stream:
   `Seek(0, STREAM_SEEK_CUR)`, `Stat`, a sniffing `Read` at the current position, then for the PNG and BMP decoders
   `Seek(0, STREAM_SEEK_SET)` and reads from offset 0. The host does the same with fewer calls. It remembers the
   current position, seeks to 0, and reads the whole stream with `ISequentialStream::Read` until a short read. It
   then picks the codec from the signature at the remembered position and decodes the bytes from offset 0. A stream
   positioned past a prefix therefore fails with `InvalidParameter`, as on Windows.
3. **Seek's 64-bit move** crosses as two x86 stack words, low then high (decision 0164's word rule), and the host
   passes them as such. Decision 0148's vtable dispatchers are keyed by x86 stack words: a target with a `long`/`ulong`
   parameter, such as CsWin32's `IStream.Seek(long dlibMove, ...)` behind WinForms' `ComManagedStream`, takes two
   words, which the dispatcher recombines into the i64 its managed signature expects. A `Seek` declared with split
   words (`uint low, int high`) shares that dispatcher. Stage 518 covers both declarations.

## Semantics that differ from Windows

- The host doesn't call `Stat`. It leaves the stream positioned at its end, while Windows leaves it after its last
  read. Neither position is documented, and Stage 518 doesn't observe it.

## Not covered

- `Image.FromStream` end to end: it still stops at an exception filter (swarm G6) and at ComWrappers' wrapper
  creation (lane B's span work), before reaching GDI+.
- GIF, JPEG, TIFF, ICO and metafiles stay named errors (decision 0146).
