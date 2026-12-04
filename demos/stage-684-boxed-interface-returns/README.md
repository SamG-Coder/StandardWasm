# Stage 684 · Boxed interface returns

Run `npm run demo -- stage-684-boxed-interface-returns` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

After the TypeConverter -1 was fixed, the native trapping WinForms build stopped with **-1** at
`SortedList<TKey,TValue>.GetEnumerator` (System.Collections MethodDef 495, IL 0x0C). That method returns its boxed
struct enumerator as `IEnumerator<KeyValuePair<TKey,TValue>>`. `box` erases the struct to `Object` on the verifier's
stack, so the return looked malformed. The IL is valid, but interface dispatch on a boxed struct isn't represented yet.
Stage 755 covers the same gap for arguments; this stage covers returns. The return is now a located -2, which a
trapping build turns into a run-time trap (decision 0180).

The same commit also reports two other valid-IL shapes as located -2s. Both are mismatches between a `Type`
descriptor and the linked `System.Type` class (decision 0110), and both had ended the WinForms build with -1:
- a call argument in the reverse direction to the existing `DescriptorAsClass` check, at
  `TypeDescriptor.DefaultTypeDescriptor.GetProperties` (System.ComponentModel.TypeConverter 1147 IL 0x32);
- a store to a local, at `Formatter.FormatObject` (System.Windows.Forms 18401 IL 0x12).

Their verification is the WinForms trapping build, which now traps those methods and continues.

The fixture is an ordinary net10.0 library, and the x86 CLR runs it as the oracle:
- **`ClassEnumeratorReturn`** returns a class enumerator as `IEnumerator<int>`. It must match the CLR in Node and Edge.
- **`RejectBoxedStructReturn`** reaches `Bag<TKey,TValue>.GetEnumerator`, which mirrors `SortedList`'s. It returns a
  nested struct enumerator boxed as `IEnumerator<KeyValuePair<TKey,TValue>>`. It must be -2 in a strict build
  (at that `ret`), and in a trapping build it must produce a trap naming `Bag\`2::GetEnumerator`.

Not covered here: a boxed `List<int>.Enumerator` returned as `IEnumerator<int>` already compiles through
`BoxAggregateToInterface`, but calling it reaches `unreachable` at run time. Interface dispatch has no arm for boxed
structs yet; that is the generic-struct boxing design, which comes next.
