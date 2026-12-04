# Stage 697 · StringBuilder span appends

`StringBuilder.Append(ReadOnlySpan<char>)` is on the WinForms startup path (#232 rows 818 and 826). It passes `ref MemoryMarshal.GetReference(value)` to the private `Append(ref char, int)`, which can pass it on to `AppendWithExpansion(ref char, int)`. A read-only span's reference is a `ReadOnlyCharacterLocation`, and a `ref char` parameter was a writable `CharacterLocation`, so the call was -2.

**Read-only `ref char` parameters.** The compiler now types a `ref char` parameter as read-only when the method body is proven never to write through it (`ReadOnlyCharacterParameters`). The method must be non-virtual. Every `ldarg` of the parameter must flow, untouched, into one of these:

- `ldind.u2`;
- `Unsafe.Add<char>`, whose result is followed the same way;
- the source of `Buffer.Memmove<char>`;
- `new ReadOnlySpan<char>(ref char, int)`;
- the matching parameter of another non-virtual method in the same assembly that passes the same proof.

`ldarga`, `starg`, storing the location, converting it to a pointer, and any other use keep the parameter writable. A read-only argument then stays -2, as before. Writable locations remain assignable to a read-only parameter, and both types use the same carrier.

`Probe.All` appends spans of 0, 1 and 2 characters (the `ldind.u2` paths) and 5 characters (`Memmove`), then appends past a 4-character first chunk (`AppendWithExpansion`). It also calls an ordinary library method whose `ref char` parameter is only read, once with a read-only span's reference and once with an array element, after a method that writes through its own `ref char`. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-697-stringbuilder-span-appends
```
