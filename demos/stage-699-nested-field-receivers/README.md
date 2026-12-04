# Stage 699 · Nested field receivers

`System.Value.TryGetValue` (System.Private.Windows.Core) reads a packed color with `_union.PackedColor.Extract()`: `ldarg.0; ldflda _union; ldflda Union::PackedColor; call PackedColor::Extract` (#232, @676). `Union` has explicit layout, so the address of its member has no field projection (decision 0137), and the call was -2. `Value` and `PropertyStore` sit under every control.

**Field chains as values.** When a value-type method calls a method on a field of one of its fields, `ldarg.0; ldflda A; ldflda B; call M()`, the chain is now read as values: each `ldflda` becomes `ldfld`, and `M` gets that value as its snapshot receiver (decision 0049). The callee must be a non-virtual instance method with no other arguments. A callee that writes `this` is still diagnosed when its own body is compiled.

- **Snapshot receivers:** the method reads its own copy, so every chain qualifies.
- **Location receivers (a real byref):** only chains that have no field projection qualify: chains through an explicit-layout owner, or chains two or more fields deep. A single sequential field keeps its location call. The copy is the location's value at the call. It differs from the CLR's byref only if the callee itself overwrites the outer storage while it runs.

`Probe.All` packs a color into a union, reads it back, reads a union that an integer filled, follows a two-level sequential chain, and reads default values. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-699-nested-field-receivers
```
