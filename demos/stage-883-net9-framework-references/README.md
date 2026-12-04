# Stage 883: .NET 9 framework references

The WinForms trap report has two "missing -4" traps, both in System.Text.Encodings.Web:

| Trap | Call | Reference |
| --- | --- | --- |
| `UnicodeRanges.CreateRange` IL_0008 | `Volatile.Write<UnicodeRange>` | System.Threading 9.0.0.0 |
| `OptimizedInboxTextEncoder.GetIndexOfFirstByteToEncode` IL_0009 | `MemoryExtensions.IndexOfAnyExcept<byte>` | System.Memory 9.0.0.0 |

The 10.0.10 shared framework's own `System.Text.Encodings.Web.dll` was built against .NET 9. Decision 0038 let a
System.Runtime 9.0.0.0 reference bind to the 10.0 pure facade. System.Threading and System.Memory aren't pure facades
in .NET 10, so their references matched nothing.

**The change (decision 0038 amendment).** CoreCLR's TPA binder accepts a framework reference whose requested version is
at most the version it has. A 9.0.0.0 reference with a framework public-key token now binds to the bundle's 10.0.0.0
assembly of the same name. Name, key and neutral culture must still match, and other version pairs stay exact.

With the binding fixed, `UnicodeRanges.CreateRange` reached `Volatile.Write<T>(ref T, T) where T : class`. Its CoreLib
body goes through the `Unsafe.As` placeholder. `VolatileCalls` now lowers the generic `Read<T>`/`Write<T>` to
`ldind.ref`/`stind.ref`: the class constraint makes `T` a reference, and the module runs on one thread.

The strict parity harness runs every case in Edge. `UnicodeRanges.BasicLatin` and `UnicodeRange.Create` match the x86
CLR. The `TextEncoderSettings` and `HtmlEncoder` cases compile past the binding and stop at recorded unrelated sites:
fixed-buffer pointer arithmetic in `AllowedBmpCodePointsBitmap.AllowChar` (MethodDef 194, IL 0x1B), and the encoder
constructor's call to `AsciiPreescapedData.PopulatePreescapedData` (201, IL 0x71). A trapping build of
the `HtmlEncoder` case must hold no trap at either former -4 site:

```powershell
npm run demo -- stage-883-net9-framework-references --no-rebuild
```
