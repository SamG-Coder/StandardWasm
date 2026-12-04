# Stage 644 · Indexing a span by a Range

Run `npm run demo -- stage-644-span-range-index` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

C# lowers `span[range]` on a span local without calling an indexer:

```
ldloca span; <range expression>; stloc rangeTemp
dup; call get_Length; stloc length
<Index.GetOffset of Start and End against length>
call Slice(int, int)
```

The span's address stays on the stack while the range is evaluated. `FrameworkName..ctor` [CoreLib,
MethodDef 19845, IL_006c] does this with ranges read from a `Span<Range>` (#593, Stage 642). It was a
located -2, because a span address was bound only when an accessor followed it directly.

The address only names the descriptor that `get_Length` and `Slice` read. So when the records from the
address to `Slice` are straight-line, the span binding (`SpanOperands.HeldRangeSlice`) turns the
address into a load of the descriptor. Straight-line means no branch target, handler boundary or
branch; no store to the local or second address of it; and no indirect store. `dup` then copies the
descriptor, `get_Length` reads one copy, and `Slice` the other. The verifier still checks every
record's types, so if anything in between consumed the value, compilation stops at a located -2.

The fixture is an ordinary net10.0 library. Each case hashes the sliced characters:

- **LocalRange:** a range in a local (`3..9`).
- **CalledRange:** a range returned by a call, evaluated with the address already on the stack.
- **FromEndRange:** from-end indices on both sides (`^7..^1`).
- **SpanElementRange:** `FrameworkName`'s shape, `text[ranges[0]]` with a `Span<Range>` element.
- **RangeOutOfBounds:** `Slice` throws `ArgumentOutOfRangeException`, which the case catches.

All five match the x86 CLR in Edge.

**WritableRange** now matches too. C# lowers `buffer[1..^1]` with a constant range through a ref local
(`ref Span<char> r = ref buffer; r.Slice(1, r.Length - 2)`). Lane C2's Stage 665 reads that ref
temporary as the span local's own address. Before that, it was a located method-level -2.
