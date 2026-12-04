# Stage 812 · Byte out conversions

`byte.CreateTruncating<T>` (#232, first JIT #1552, @0x2a) passes `ldloca` of its byte local as `out byte` to `Byte.TryConvertFromTruncating<T>`. If that fails, it calls `T.TryConvertToTruncating<byte>(value, out byte)`.

- **Byte local addresses:** Stage 676 gave byte *parameters* a byte cell. A byte local's address now shares one byte cell with the local the same way, starting at zero.
- **Writable `ref byte` proof:** Stage 678 made a `ref byte` parameter writable when its body provably only reads and writes through it. The proof now covers these writer shapes:
  - a conditional expression computing the stored value (`result = v >= 255m ? 255 : …`): every arm is followed, with a bounded number of paths;
  - `box`/`unbox.any` of the value;
  - a `newobj` of a MethodDef constructor above the location;
  - generic `ldobj`/`stobj`/`initobj` of `T` (T = byte).
- **Byte `initobj`:** a closed byte `initobj` (`result = default` for T = byte) stores zero through the byte location, in linear memory when the location is native.

`Probe.All` truncates int, long, ulong, char and short values to bytes. It also runs library methods that write `out byte` through a conditional and `default`, and a generic `out T` for T = byte, into a local and an array element. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap. Conversions from `decimal` reach decimal arithmetic that remains unsupported, so they are not in `All`.

```sh
npm run demo -- stage-812-byte-out-conversions
```
