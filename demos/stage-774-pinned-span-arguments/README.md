# Stage 774: pinned span arguments

System.Drawing's `FontFamily.GetName(Span<char>, ushort)` pins its span parameter with `fixed (char* p = name)`.
The IL is `ldarga.s` of the `Span<char>` argument, a call to `Span<char>.GetPinnableReference` on that address,
then `conv.u`. The resulting pointer goes to `GdipGetFamilyName`. This is a #232 startup row (JIT #2250).

The library pins a span parameter in each of four cases:

- **StackallocName:** a stackalloc'd buffer of 32 characters, filled through the pointer and sliced at its first NUL.
- **SlicedName:** a slice of a stackalloc'd buffer. The writes land after the slice's start.
- **ArrayName:** a span over a `char[]`. The CLR pins the array and the writes land in it. A Wasm GC array has no
  linear-memory address, so the pin traps instead of passing a copy whose writes would be lost. The stage expects the trap.
- **EmptySpanPin:** an empty span, which pins to a null pointer.

The x86 CLR is the oracle, and the stage verifies in Edge:

```powershell
npm run demo -- 774 --no-rebuild
```
