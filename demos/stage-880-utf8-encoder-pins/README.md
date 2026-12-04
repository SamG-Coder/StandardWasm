# Stage 880: UTF-8 encoder pins

`UTF8Encoding`'s char[], string and span overloads pin their arguments (`fixed`) around `GetByteCountCommon` and
`GetBytesCommon` (#232 startup rows 558 and 566). Two changes make every overload run:

- **An offset pointer as a read-only input.** `GetBytes(string, int, int, byte[], int)` passes `pChars + charIndex` to
  `GetBytesCommon`. `NativeInputPins` accepted only the pin's own pointer there, so `ReadOnlyStringPins` could not prove
  the string pin read-only, and CoreLib MethodDef 19428 stopped at IL 96. The proof now also accepts the pointer plus a
  value-only offset (constants, argument and local loads, conversions and arithmetic), and array lengths above it. The
  string becomes decision 0077's frame copy, which `GetBytesCommon` only reads.
- **Native span views.** `GetBytes(ReadOnlySpan<char>, Span<byte>)` over a `stackalloc` buffer pins a byte span that
  has no owner array. Lane C3b's native-view pin (the view pins to its own address, with no block to copy back) is the
  same fix this stage needed; before it, the pin copied through a null owner and raised a null dereference.

Strict compilation of any case stops in the argument-exception path's resource lookup at
`CompareInfo.NlsCompareStringOrdinalIgnoreCase` (CoreLib 13365, IL 0x01). So, as in Stage 641, one decision 0180
trapping build of `Probe.All` runs in Edge. It must return the x86 CLR's value without reaching a trap, and no trap may
remain in `UTF8Encoding`'s `GetByteCount`/`GetBytes` overloads or their `Common` helpers:

```powershell
npm run demo -- stage-880-utf8-encoder-pins --no-rebuild
```
