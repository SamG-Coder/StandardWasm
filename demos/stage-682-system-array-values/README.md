# Stage 682 · `System.Array`-typed values

Run `npm run demo -- stage-682-system-array-values` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point
`STANDARDWASM_COMPILER_PATH` at it.

Decision 0218 explains the design. WinForms' `Control.CreateControl` (System.Windows.Forms 3442, IL 0x46)
copies its children through `ArrangedElementCollection.CopyTo(Array, int)`, then CoreLib's `List<T>`
`ICollection.CopyTo`. That path reads `array.Rank` and runs `Array.Copy` from an `IArrangedElement[]` into a
fresh `Control[]`. Before this stage, passing any array to an `Array` parameter was a -2 at the call.

The fixture mirrors that path with its own `IElement`/`Control` types. It also covers:
- `Length` and `Rank` on `Array` parameters;
- a downcast that fails at a middle element (InvalidCastException, after the earlier elements are stored);
- unrelated element types: ArrayTypeMismatchException caught directly, and as the ArgumentException that
  `List<T>` turns it into;
- upcasts into `object[]` and `IElement[]`;
- an overlapping copy within one array;
- the range checks (ArgumentException, ArgumentOutOfRangeException, ArgumentNullException).

The x86 CLR runs the same DLL as the oracle, and Edge must match its 11 results, including `Array` locals and `SharedArrayPool<T>`'s store into an `Array` struct field and `Unsafe.As<T[]>` load (CoreLib 14890 IL 0x62).

A `Reject*` kernel must be diagnosed -2 at the IL offset the oracle reads from its own call instruction: a
primitive source vector, because packed heaps erase element distinctions such as bool/byte and int/uint.

`WithRankTwoArray` reads `Array.Length` of a `Control[]` in a module that also builds a rank-2 `int[,]`. Decision
0105 stores `T[,]` in its element's vector, so this was diagnosed -2 module-wide. Since the decision 0218 amendment
(Stage 792), only an `Array` value of the Int32 or Int64 vector is ambiguous, and it traps at run time. This value
matches the CLR.

Not covered yet: interface downcasts, boxing, unboxing and primitive widening in `Array.Copy`. Each of these
traps instead of copying. `isinst`/`castclass System.Array`, and the other `Array` members, keep their
existing located diagnoses.
