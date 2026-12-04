# Stage 892 · Spans over native fixed buffers

Lane D, #232, on the paint path. TextRenderer's font comes from WinForms' `FontCache.Data.FromFont`, which fills a CsWin32
`LOGFONTW` and passes `&logFont` to `CreateFontIndirect`. Its face name is `__char_32`, a C# `fixed char Value[32]`, and
CsWin32 reads and writes it through a span: `AsSpan() => MemoryMarshal.CreateSpan(ref Value[0], 32)`. In the reference
app's trap list, FromFont was -2 at IL_00FA.

Because the struct's address goes to native code, the local lives in a native frame slot in linear memory. Three
shapes had no lowering there:

1. **`MemoryMarshal.CreateSpan<T>` / `CreateReadOnlySpan<T>(ref T, int)` over a native address.**
   - The address comes from `ldflda Value; ldflda FixedElementField` through a linear-memory receiver.
   - The factories' bodies are exactly `new Span<T>(ref reference, length)`. So for char, byte/bool and writable int spans,
     the call now lowers to that constructor's `LocationAsSpan` record ([FactorySpans.cs](../../src/PortableCompiler/FactorySpans.cs)).
   - Typing admits a native address in the reference's place, which becomes the `Span<T>(void*, int)` native view.
   - One difference from the CLR: the view rejects a negative length (ArgumentOutOfRangeException). The CLR doesn't
     check it, and its span would then be unusable.
2. **`ldloca s` of such a native struct local passed to its own members** (`logFont.FaceName = name`).
   - That address is now the slot's native address ([NativeFrameWasm.cs](../../src/PortableCompiler/NativeFrameWasm.cs)),
     because the local lives there for the whole frame.
   - A value method receiving it uses NativeReceiverCalls' linear-memory body, so it reads and writes the same bytes as
     on the CLR. Any consumer without a native form is diagnosed at that consumer.
   - This rule comes before Stage 804's value-copy receiver. A copy is exact for getters that return values, but not
     for `FaceName`'s getter, which returns a span into the receiver.
3. **`destination[source.Length] = '\0'`** (CsWin32's `SpanHelpers.CopyAndTerminate`).
   - The index is another span's `Length` (`ldarga other; call get_Length`). That call only reads the other descriptor,
     so it can't replace this span ([SpanOperands.cs](../../src/PortableCompiler/SpanOperands.cs)), as #593's slice scan
     already accepted.

## Kernels (`Probe`, CsWin32's declarations reproduced in an ordinary library)

| Case | What it checks |
| --- | --- |
| `PointerReceiver` | `p->lfFaceName.AsSpan()` writes land in the struct; CreateFontIndirectW and DeleteObject succeed |
| `LocalReceiver` | `font.FaceName = "Segoe UI"` on a local whose address goes to CreateFontIndirectW |
| `SpanThenAddress` | FromFont's order: read the name back, replace it when empty, then the native call |
| `Truncated` | a 40-character name keeps 31 characters and the terminator |

Each kernel reads the stored name back through a plain `char*`, so a write to a copy would show as a different value.
The runner builds `Probe.All` in trapping mode (decision 0180) and runs it in Edge, which must return the x86 CLR's value.

```
npm run demo -- stage-892-native-fixed-buffer-spans --no-rebuild
```

## Not covered

A fixed-buffer struct that never reaches native code is still a managed value: its per-element slots can't back a span.
FromFont's first `LOGFONTW` (`candidate`) is that case, so FromFont as a whole still waits on the next stage, 893.
