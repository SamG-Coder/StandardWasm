# Stage 778: array pin provenance

CoreLib's `DecoderNLS.GetChars` and `Encoding.GetChars` pin their arrays in a form decision 0105 didn't lower:

```csharp
fixed (byte* p = &MemoryMarshal.GetArrayDataReference(array))
```

The code they call while pinned also allocates and indexes arrays of its own. This stage covers the second part of
decision 0105's amendment (#232).

- **The GetArrayDataReference pin form.** The pinned `T&` local becomes a pinned array, copied in and back like
  `fixed (T* p = array)`. As with the call itself, a null array raises `NullReferenceException` and an empty array
  gets a non-null address.
- **Array provenance.** The proof no longer rejects every element access of the pinned storage in scanned callees.
  An array there is either freshly allocated or arrived another way, and it can never be the pinned one, because the
  proof refuses every way the pinned array could get in:
  - field loads of such arrays;
  - casts to them;
  - the compiled method passing them to a call.
- **Interface calls.** The closed-world targets now cover interface slots.

The cases run against the x86 CLR in Edge:

- **ArrayDataReferencePin**, **CharacterReferencePin:** writes through the pin reach the array.
- **EmptyArrayReference:** an empty array pins to a non-null address.
- **NullArrayReference:** a null array raises `NullReferenceException`.
- **CharacterPin:** a `char[]` pin of this form wraps a byte pin across a callee that fills fresh `char[]` and
  `byte[]` arrays.
- **ClassicCharacterPin:** the `fixed (char* p = array)` form, for comparison.
- **InterfaceCallInPin:** a pin across `IChecksum.Sum`. Both implementations are in the proof, and one of them
  copies into a fresh array.
- **PinnedArrayPassed:** the pinned array itself is handed to a callee, so the pin stays a located -2.

```powershell
npm run demo -- stage-778-array-pin-provenance --no-rebuild
```
