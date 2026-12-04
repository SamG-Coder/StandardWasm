# Stage 640 · Image.FromStream through WinForms' managed IStream

Run `npm run demo -- stage-640-image-from-stream` on Windows with the .NET 10 SDK, the x86 .NET and Windows Desktop
runtimes, and Microsoft Edge. Add `--no-rebuild` to reuse the last compiler build, or set `STANDARDWASM_COMPILER_PATH`.

This is #448 phase 3, from lane C2 of #329. The fixture calls System.Drawing's own `Image.FromStream(new MemoryStream(png))` and `new Bitmap(stream)`, compiled from the unchanged Windows Desktop assemblies.
- WinForms wraps the stream in its COM-callable `IStream` (`ComManagedStream` in System.Private.Windows.Core), built with `ComWrappers`.
- GDI+ reads the image through it. The browser's GDI+ host does the same through the guest's vtable (decisions 0148 and 0207).

The x86 CLR runs the fixture against the real gdiplus.dll, and its results are the oracle (`Oracle/`).
- Each image kernel hashes the size, pixel format, flags and every `GetPixel` value.
- The decoded ARGB pixels are saved as evidence next to the results.
- Edge compiles the fixture with the fixture's references and the direct references of the three Windows Desktop assemblies that hold System.Drawing's code.

## Exception filters (run and match)

The first stop of `Image.FromStream` was the exception filter in `Image.GetAnimatedGifRawData`:

```csharp
catch (Exception e) when (e is UnauthorizedAccessException or DirectoryNotFoundException or IOException or
    NotSupportedException or ObjectDisposedException or ArgumentException)
```

`ExceptionFilters.Bind` used to accept only `e is A || e is B`. It now accepts 2 to 8 alternatives, in both forms Roslyn emits: `or` patterns, which end in `brfalse`, and `||` chains, which end in `ldnull; cgt.un`. A longer list, or any filter that isn't a pure type test, stays a located -2.

The CLR runs the tests in IL order, stops at the first match, and treats an exception thrown inside the filter as false. Testing every alternative at dispatch (`ref.test`, OR'd) selects the same handler, because `isinst` and `ldloc` can't throw and have no side effects.

`Filters.cs` throws eight exception types through each filter, and every result must match the CLR:

| Kernel | Filter | Windows x86 result |
| --- | --- | --- |
| `FilterSixTypes` | The six types above, then `catch (InvalidOperationException)`, then `catch (Exception)` | `11111123` |
| `FilterThreeTypes` | `e is IOException \|\| e is ArgumentException \|\| e is NotSupportedException`, then `catch (Exception)` | `54445455` |
| `FilterUnmatchedLeavesMethod` | The filter is the only clause, so unmatched types leave the method | `67776776` |

The results also check two rules:
- **Derived types match their base:** `EndOfStreamException` matches `IOException`, and `ArgumentNullException` matches `ArgumentException`.
- **IL order wins:** `ObjectDisposedException` is also an `InvalidOperationException`, but the earlier six-type filter takes it.

## Image kernels (recorded stop)

The six image kernels don't compile yet. Each stops at the same located -2, which `verify.mjs` records. The stage fails if the stop moves or a kernel starts compiling, so the record has to be updated with the compiler.

- **First stop:** System.Drawing.Common MethodDef 962 (`Image.GetAnimatedGifRawData`), IL 0x53. This is the pinned store of `BufferScope<Guid>.GetPinnableReference()`, the buffer's first element pinned for GDI+. The `BufferScope<Guid>` constructor over `stackalloc` storage at IL 0x42, the earlier stop, now compiles on the milestone branch.
- **Further stops on the path:** #448 lists them with their owners.
