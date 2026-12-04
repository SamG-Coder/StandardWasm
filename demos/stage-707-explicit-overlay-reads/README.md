# Stage 707: Explicit-layout overlay reads

`Guid(string)` [CoreLib MethodDef 5179] fills a `GuidResult` local through `ref` in `TryParseGuid<char>`. It then
assigns `this = result.ToGuid()`. `GuidResult` is an explicit-layout `ref struct` whose overlapping members
(`_a`, `_bc`/`_b`/`_c`, `_defg`/`_de`/`_d`/`_fg`, `_hijk`) store Guid's 16 bytes. `ToGuid`'s body reinterprets them:

```
ldarg.0; call Unsafe.AsRef<GuidResult>(in this); call Unsafe.As<GuidResult, Guid>(ref); ldobj Guid; ret
```

## The overlay read

An explicit value's methods take their receiver by value (decision 0049), and its members live in slots
(decision 0137). A non-overlapping member gets its own slot; overlapping integer members share one merged i64
slot. `UnsafeCalls.OverlayRead` turns `Unsafe.As<TFrom, TTo>` followed directly by `ldobj TTo` into one
`OverlayValue` record. That record reads each `TTo` field from the `TFrom` slot holding its bytes, at a byte
shift, and builds `TTo` with `struct.new`. `ValueOperands.LowerReceiver` accepts the receiver feeding it, past the
`AsRef` Nop, as it accepts `ldfld`.

It is exact only where every `TTo` byte is one `TFrom`'s members store:

- every `TTo` field is an integer whose native width is its storage width (no `bool`, `char` or float);
- each field sits at the offset natural alignment gives, checked against the native layout, so `Pack` or an
  explicit size is refused;
- each field lies inside one `TFrom` slot, and every one of its bytes is covered by a `TFrom` member.

Anything else keeps the located -2, and so does an address on the stack: StackDepths requires the `TFrom`
value itself. Each field's (slot, shift) is kept in the unused records of the call and the `ldobj`, with kind
zero, as switch tables keep their targets.

## Cases

- **PlainRef, GenericRef, WholeThis, WideFields:** controls for the other parts of `Guid(string)`'s shape. They
  cover a struct local passed by `ref` to an ordinary or generic method, `this = result.ToX()` in a struct
  constructor, and field-by-field copies out of an explicit struct. All match the x86 CLR.
- **WideCopy:** `WideResult` mirrors `GuidResult` (plain struct). `ToWide()` is `ToGuid`'s body over a 16-byte
  `Wide` with Guid's field mix. Every field, including the sign of the shorts and the bytes inside merged slots,
  matches the CLR in Edge.
- **WideGap:** `GapResult` stores no member at bytes 9 to 14. Its `ToWide()` is refused at the `ldobj` [IL 0x0B].
- **WideRef:** the same as WideCopy with a `ref struct` result. The constructor's explicit `ref struct` local
  fails as a whole while its local signature is read [IL -1].
- **GuidParse, GuidFormats:** still a located -2 in `Guid(string)`. The `ldloca.s 0` at IL 0x19 passes `ref
  GuidResult` to `TryParseGuid<char>`, which writes its fields and calls `SetFailure` through it. That needs a
  managed location of an explicit-layout value, which doesn't exist yet. `ValueOperands` gives explicit values no
  location. The linker reports the stop at the constructor's `stobj` [IL 0x29], after
  `NativeFrameWasm.BorrowConsumedAt` remaps it.

## Run

```powershell
npm run demo -- stage-707-explicit-overlay-reads --no-rebuild
```
