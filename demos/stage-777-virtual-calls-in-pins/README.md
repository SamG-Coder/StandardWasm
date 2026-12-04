# Stage 777: virtual calls in pins

`fixed (byte* p = array)` copies the array into native memory for the pin and copies it back afterwards (decision 0105).
That copy is exact only when no managed code touches an array of the same element storage while the pin is live. The
proof scans the method and everything it can call.

Until now, any virtual call inside the pin failed the proof. CoreLib makes such calls in `DecoderNLS.GetChars`, in
`Encoding.GetChars` (through `GetCharsCommon`) and in `EventSource` (#232).

Decision 0105's amendment resolves a virtual call's possible targets in the bundle's closed world (`VirtualTargets`):

- every class derived from the slot's class in its image, with the override it runs;
- `MethodImpl` bodies;
- a check that no other bundle image derives from that hierarchy.

The pin is exact when every target is alias-free, and otherwise stays a located diagnostic.

The library has two hierarchies:

- **`Checksum`:** every override only uses its pointer.
  - **AdditiveSum** and **WeightedSum** pin a `byte[]` across `checksum.Sum(p, n)`. `Weighted` reads an `int[]`
    field, which is another storage, so it cannot alias the pin.
  - **EitherReceiver:** the receiver is base-typed, so both overrides are in the proof.
  - **WritesThroughPin:** an inherited override plus pointer writes. The writes reach the array after the pin.
    `Weighted`'s constructor fills its `int[]` through `newarr; dup; ldtoken; InitializeArray`, which can only
    write the fresh array.
- **`Reader`:**
  - **AliasingOverride:** `TableReader.Read` reads a static `byte[]`, so the pin across `reader.Read(p)` stays a
    located -2 at the pin.

The x86 CLR is the oracle, and the stage verifies in Edge:

```powershell
npm run demo -- stage-777-virtual-calls-in-pins --no-rebuild
```
