# Stage 720 · Struct word reads

`Guid.GetHashCode` and `Guid.EqualsCore` (behind `==`, `!=` and `Equals`) read Guid's 16 bytes as four `int` words: `ref int r = ref Unsafe.AsRef(in _a)`, then `r` and `Unsafe.Add(ref r, k)`. They are on the WinForms startup trace (first JIT #102 and #1568, #232), and the address `ldflda Guid::_a` was -2.

**Word reads.** `StructWordReads` handles exactly this shape. A `ref int` local is assigned once, from `Unsafe.AsRef<int>` of a field address on a struct argument (the method's own receiver or a `ref S` parameter), and every path past the assignment goes through it. When every use of the local is `ldind.i4` of it, or of `Unsafe.Add<int>(ref it, k)`, each use reads the word directly: the little-endian OR of the integer fields that cover bytes `offset + 4k` to `offset + 4k + 3` of the struct's native layout (decision 0071), masked to their widths. A `ref S` parameter is read at each use, as the CLR's alias would be.

A word that straddles a field, includes padding or a non-integer field keeps the -2. So does any other use of the alias: storing it, taking its address, or a second assignment.

`Probe.All` hashes and compares Guids, including `Guid.Empty` and a default Guid. It also runs the same shape in an ordinary library: a struct of `int`, two `short`s and four `byte`s read as three words through its own receiver, through two `ref` parameters, and through a class field's address. Negative and high-bit values check that each field contributes only its own bytes. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-720-struct-word-reads
```
