# Stage 473 · Sibling class joins

Run `npm run demo -- stage-473-sibling-class-joins` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Part of #329's sweep: valid IL must never be reported as malformed (-1). The top -1 site in the
Stage 117 census was `System.Random::.ctor` IL 0x26, reached by 31 methods:

```csharp
_impl = GetType() == typeof(Random) ? new XoshiroImpl() : new CompatDerivedImpl(this);
```

Each arm of the conditional pushes a different class, and the two stack states meet at the
`stfld`. The stack join accepted two classes only when one derived from the other. ECMA-335
III.1.8.1.3 merges two reference types to their closest common supertype, so sibling classes now
merge to their nearest common base class, and consumers verify against that. Interfaces and
non-class types keep the existing rules. A join with no common class is still rejected.

The fixture is an ordinary net10.0 library with an abstract `Shape` and `Square`, `Triangle` and
`RightTriangle` below it:
- `ReturnedJoin` returns the conditional.
- `FieldJoin` stores it in a base-typed field.
- `DeeperJoin` merges a grandchild with a child.
- `ArgumentJoin` passes the conditional straight to a `Shape` parameter.
- `InterfaceJoin` merges classes related only through an interface.

On main, `FieldJoin`, `DeeperJoin` and `ArgumentJoin` were -1. All five now match the x86 CLR in
Edge.
