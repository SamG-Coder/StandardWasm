# Stage 490 · Virtual dispatch on exchanged receivers

Run `npm run demo -- stage-490-external-virtual-receivers` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point
`STANDARDWASM_COMPILER_PATH` at it.

Exports may now pass managed classes to the host and take them back. The fixture is an ordinary
.NET Standard 2.0 library, compiled as one module with every `Exports` method as an export. Edge
runs call sequences like the ones below, and the x86 CLR runs the same sequences through reflection
as the oracle:

1. `Make(kind, size)` returns a `Rect`, `Square`, `Triangle`, `Circle` or null.
2. The host passes that reference back to `AreaOf`, `SidesOf`, `NameLength`, `MeasureOf` or
   `TwiceOf`.

The receivers come from another export, so none is proven exact, and each call goes through the
decision 0050 dispatcher. The calls cover:

- an abstract slot, virtual slots inherited from the base, and an interface implemented by the base
- an override chain, where `Square` overrides `Rect` and calls `base`
- a sealed `Triangle`
- receivers read from fields (`Hold` → `HeldArea`/`HeldMeasure`) and from array elements
  (`HeldItems`, `Line` → `Total`)
- a field the host replaced through `Swap`
- null receivers, which raise `NullReferenceException`

`Rejected.InterfaceParameter` must be diagnosed (-2), because an interface export parameter is
`eqref` to Wasm. Before decision 0143, the whole module returned -2 at `Shape.Measure` IL 0x0001.
See [decision 0143](../../docs/decisions/0143-dispatch-on-exchanged-receivers.md).
