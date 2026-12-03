# Stage 653 — Buffer.BlockCopy on byte arrays

`MemoryStream.Read` and `Write` (and `EventSource`'s `FieldMetadata.Encode`) copy with
`Buffer.BlockCopy(Array, int, Array, int, int)`. Its parameters are typed `System.Array`, which
StandardWasm does not represent as a reference, so the WinForms discovery census (#232) stopped at
each call.

The call now lowers like `Array.Copy` (`ArrayCopyWasm`). `BlockCopy` counts bytes. On arrays of
one-byte elements the byte offsets and count are element indices and a length, so only those
arrays are admitted. `BlockCopy` checks every negative argument
(`ArgumentOutOfRangeException`) before either range (`ArgumentException`). The lowering keeps that
order, and `array.copy` gives the same result as `memmove` when the ranges overlap.

Cases, an ordinary net10.0 library compared with the x86 CLR in Edge:
- **Copies:** offsets, a full copy and zero bytes.
- **Overlaps:** forward and backward overlap within one array.
- **Failures:** null source, null destination, negative offset, negative count and both
  range overflows. A source overflow combined with a negative destination offset still throws
  `ArgumentOutOfRangeException`.
- **IntArrayDiagnostic:** `BlockCopy` on `int[]`, a located -2 at the call.

```powershell
npm run demo -- stage-653-buffer-block-copy
```
