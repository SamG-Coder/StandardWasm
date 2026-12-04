# Stage 795 · `ObjectEqualityComparer<T>.IndexOf`

Run `npm run demo -- stage-795-object-comparer-index-of` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

`Array.IndexOf<T>` and `List<T>.IndexOf` search with `EqualityComparer<T>.Default.IndexOf`. For a T without
`IEquatable<T>` that is `ObjectEqualityComparer<T>.IndexOf`, a #232 startup row (IL 0x3F). Two problems stopped it:

- **`readonly. ldelema !T`** was an unsupported opcode. Its loop calls `array[i].Equals(value)` as
  `readonly. ldelema !T; ldarg.2; box !T; constrained. !T callvirt Object::Equals`.
  - The prefix only skips ldelema's covariance check. Vectors are exact (decision 0218), so it decodes as `ldelema`.
  - For a reference T, the address feeds only the constrained call, and the CLR dereferences it there. The loads
    and box in between can't change the array, so it folds to `ldelem T` and an ordinary callvirt, as
    `ConstrainedReferenceCalls` folds a local's address.
- **`RuntimeHelpers.IsBitwiseEquatable<T>()`** is a JIT intrinsic whose IL throws InvalidOperationException.
  `Array.IndexOf<T>` calls it right after its range checks, at a branch target, and the existing lowering skipped
  calls at branch targets. It now lowers there too: a call without arguments becomes a constant in the same slot.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build whose runs must
not fire a trap:
- `Array.IndexOf` over a class array by reference, with a start index, and with a miss;
- `List<T>.IndexOf` with a null element;
- an overridden `Equals`;
- `Array.IndexOf<object>`.

A value-type T keeps its existing path.
