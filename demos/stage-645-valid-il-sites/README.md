# Stage 645 — Valid IL that was reported as malformed

The WinForms discovery census (#232) found two sites where the compiler returned
status -1, which means malformed IL, on valid IL. This ordinary C# library
reproduces both shapes and compares them with the x86 CLR in Edge.

- **Reference identity across unrelated static types.** `Form.AfterControlRemoved`
  compares a `Control` with the `IButtonControl` that `AcceptButton` returns
  (`bne.un.s`). Neither type is assignable to the other, but ECMA-335 III.1.5
  allows `ceq`, `beq` and `bne.un` on any two object references; equality is
  identity. Every object reference lowers to a Wasm GC reference, so `ref.eq`
  implements it. `InterfaceIdentity` clears the accept, cancel and client slots
  only for the identical object.
- **Field reads through a returned ref to an explicit union.**
  `ActiveXImpl.get_AmbientBackColor` reads `VARIANT.data.intVal`. The
  `[UnscopedRef]` property returns a `ref` to an explicit-layout union, and `ldfld`
  reads through it. A read loads the location's current snapshot and then
  the overlapping slot. `UnionFieldThroughRef` reads the long, int and short
  views of one slot inside a try/finally.
- **Stores through that ref.** Writing an explicit union's field through a
  managed location rewrites the overlapping slot inside the location's snapshot
  ([decision 0238](../../docs/decisions/0238-explicit-values-at-locations.md),
  Stage 862). `UnionStoreThroughRef` writes the int view and reads the long and
  int views back. It was a located -2 at its `stfld` before.

VARIANT itself nests its union in a sequential struct inside a second explicit
union (with `DECIMAL`), and `VARIANT.vt` returns a `ref` to a scalar field of its
receiver. Those are separate located -2 sites, so the fixture uses one explicit
union and passes the type tag.

After building the compiler, run on Windows with x86 .NET and Edge:

```powershell
npm run demo -- stage-645-valid-il-sites
```

Results are written to `artifacts/stage-645-valid-il-sites/results.json`.
