# Stage 771 — Native-int values through returned refs

`Dictionary<TKey, TValue>.TryGetValue` calls `FindValue`, which returns `ref TValue` into an entry (or a
null ref), then copies the value into the `out` parameter with `ldobj !TValue; stobj !TValue`, or clears
it with `initobj !TValue`. With `TValue = IntPtr` the closed location is a native-int cell
(`NativeIntLocation`), which the `ldobj`/`stobj`/`initobj` lowering did not admit, so CoreLib's
`TryGetValue` became a located -2 at IL 0x12 (trap #55 in a trapping build). That blocked lane A's
SystemEvents Stage 757 in Edge (#232).

The managed-cell form now also serves `nint` and `nuint` through the native-int cell, as `ldind.i` and
`stind.i` already did.

Cases, an ordinary net10.0 library compared with the x86 CLR in Edge (a `Map<TValue>` with
Dictionary's entry layout and `FindValue`/`TryGetValue` IL shape):
- **NativeIntFound**, **NativeUIntFound**: `ldobj`/`stobj` through the returned ref.
- **NativeIntMissing**: the not-found path's `initobj` clears a previously set `out` value.
- **NativeIntReplace**: a store through the returned ref (`stobj`), read back.
- **Int32Control**: the existing `Int32` path.

```powershell
npm run demo -- stage-771-native-int-ref-values
```
