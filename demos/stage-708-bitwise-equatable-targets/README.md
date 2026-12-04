# Stage 708: IsBitwiseEquatable<T> at a branch target

`Array.IndexOf<T>(T[], T, int, int)` [CoreLib MethodDef 721] checks its arguments, and every check branches
to `call RuntimeHelpers.IsBitwiseEquatable<T>()` at IL 0x21. The JIT folds that intrinsic, but its IL body only
throws. Stage 652's fold (d2b4f31d) skipped calls that are branch targets, so every `Array.IndexOf<T>`, and every
`List<T>.IndexOf`, `Contains` and `Remove`, kept the call. A trapping build stopped at its body, and a plain
build stopped at `MemoryMarshal.GetArrayDataReference<T>` [5, 31670, 1] on the value-type path. That was the
`GetArrayDataReference<Form>` startup row on #232.

The fold now also applies at a branch target, since a Constant may stand there, as `sizeof` does. The
`brtrue`/`brfalse` that consumes it becomes a `Nop` or an unconditional `Branch`. Then, as decision 0104 does
for feature queries, the code no longer reachable is removed in methods without exception clauses. For a
reference `T`, `Array.IndexOf<T>` no longer contains the `GetArrayDataReference<T>` path, which has no
representation here and which the CLR never runs for that `T`.

## Cases

- **ListOfItems:** the control. A `List<Item>` of a class from this assembly, without a search, matches the
  x86 CLR in Edge.
- **StringSearch, SearchChecks:** `string` isn't bitwise-equatable, so the search uses
  `GenericEqualityComparer<string>`. A plain build now stop at the next located -2s:
  - `CompareInfo.NlsCompareStringOrdinalIgnoreCase` [5, 13365, 1], which the string closure reaches;
  - `GenericEqualityComparer<string>.IndexOf` [5, 41685, 71], its `constrained. callvirt
    IEquatable<string>.Equals` after Stage 795's `readonly. ldelema` (G4's row on #232).

  A trapping build of StringSearch returns the CLR's 2311 in Edge.
- **ItemSearch:** a class from this assembly, like WinForms' `Form`. `List<Item>.IndexOf` and
  `Array.IndexOf<Item>` reach `ObjectEqualityComparer<Item>.IndexOf` (Stage 795) and match the x86 CLR in Edge.
  In a plain build, the pruned `GetArrayDataReference<Item>` path would otherwise stop the module.
- **IntSearch:** the fold is true for `int`, so the search takes the value-type path and stops at the
  `Unsafe.As<int, int>` placeholder [5, 33647, 0].

## Run

```powershell
npm run demo -- stage-708-bitwise-equatable-targets --no-rebuild
```
