# Stage 592 · Generic byte ldobj and stobj

Run `npm run demo -- stage-592-generic-byte-objects` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm G7 (#329). CoreLib's UTF-8 number formatting writes digits backwards through a generic
pointer, `*(--bufferEnd) = TChar.CastFrom(...)`, which is `stobj !!TChar` with `TChar = byte`
(`Number.UInt32ToDecChars<byte>`, reached from `Int32.ToString` paths in WinForms data binding,
`TypeDescriptor` and networking). A closed generic `ldobj`/`stobj` already lowered 16-, 32- and
64-bit elements. A byte element was -2. It now lowers to `ldind.u1`/`stind.i1`, like the packed
16-bit case. The verifier still admits `stind.i1` only through native and writable byte
addresses, never through a static RVA byte location.

Cases (an ordinary C# library with generic `T*` helpers, compared with the x86 CLR):
- **StoreAndLoadBytes:** generic stores and loads through a `stackalloc` byte buffer.
- **HighBytesZeroExtend:** bytes 200 and 255 read back unsigned.
- **Utf8Digits:** the `UInt32ToDecChars` shape, writing digits backwards with `T = byte`.
- **Utf16DigitsStillWork:** the same helper with `T = char`, which already compiled.

On main a5ea42bc the first three cases were -2. All four now match the x86 CLR in Edge.
