# Stage 874 · Read-only character walks through ref locals

`SearchValues<char>` over a large non-ASCII set is CoreLib's `BitmapCharSearchValues` (#232). Its `IndexOfAny`,
`IndexOfAnyExcept` and `LastIndexOfAny` pass `ref MemoryMarshal.GetReference(span)`, a read-only character location,
to a private `IndexOfAny<TNegator>(ref char, int)`. That method copies the location into ref locals and walks them:

```csharp
ref char end = ref Unsafe.Add(ref searchSpace, length);
ref char cur = ref searchSpace;
while (!Unsafe.AreSame(ref cur, ref end)) { char c = cur; ...; cur = ref Unsafe.Add(ref cur, 1); }
return (int)((nuint)Unsafe.ByteOffset(ref searchSpace, ref cur) / sizeof(char));
```

**Read-only proof through ref locals.** A `ref char` parameter becomes read-only when its body provably never writes
through it. The proof now also follows the location into a local: every `ldloc` of that local must reach a read in
the same way, and `ldloca` of it keeps the parameter writable. It also accepts `Unsafe.AreSame<char>` and
`Unsafe.ByteOffset<char>`, which never access memory. Calls to `Unsafe` match both CoreLib's own methods and other
assemblies' member references, so an ordinary library's walk is proven too.

**`Unsafe.AreSame` and `Unsafe.ByteOffset` over characters.** `AreSame<char>` accepts a read-only character location
(the same carrier as a writable one). `ByteOffset<char>` is new. A managed character location is a `Chars` owner and
an element index, so within one owner the offset is twice the index difference. A native one (null owner) holds a byte
address, so the offset is the address difference. Locations in different owners have no address difference in this
model, since the CLR's answer depends on where the GC placed each object, so that case traps instead of guessing.

`Probe.All` runs:
- an ordinary library's forward and backward vowel walks over strings and slices;
- a copy of `BitmapCharSearchValues`' shape: an instance generic over a static-abstract negator, a `uint[]` bitmap and
  the ref-local walk;
- CoreLib's `SearchValues.Create` over 300 non-contiguous characters, which picks `BitmapCharSearchValues` on the x86
  CLR (recorded in the oracle as `searcher`) and in Wasm, with `IndexOfAny`, `LastIndexOfAny`, `IndexOfAnyExcept`
  and `Contains`.

A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-874-char-reference-walks
```
