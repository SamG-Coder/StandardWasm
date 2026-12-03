# Stage 562 · Float frame slots

Run `npm run demo -- stage-562-float-frame-slots` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

System.Drawing's `Font.GetHeight(Graphics)` passes `&height` (a `float` local) to
`GdipGetFontHeight(GpFont*, GpGraphics*, float*)`. `Font.Size` and `Graphics.DpiY` do the same.
Swarm G1 found these sites on #329. They stopped about 20 reached WinForms methods.

An address-taken local that is converted to a pointer lives in a native frame slot, so the local
and every pointer to it see the same bytes (Stage 132). Integer words, longs, narrow integers and
blittable structs had slots, but floats did not, so `&height` was -2. `float` and `double` locals
and parameters now get four- and eight-byte IEEE slots: `ldloc` reads them with
`f32.load`/`f64.load` and `stloc` writes them with `f32.store`/`f64.store`. Those instructions are
bit-exact, so an integer view of the same slot sees the CLR's bits, including NaN payloads. A
parameter's slot starts as the argument.

Cases:
- **FloatOutPointer:** `Font.GetHeight`'s shape, a callee writing through `float*`.
- **DoubleThroughPointer:** `*value *= by` repeated through a `double*`.
- **FloatParameter:** a parameter's slot is written through `&value`, then read as the parameter.
- **FloatBits, DoubleBits:** `*(int*)&f` and `*(long*)&d` read and write the raw bits, including
  a quiet NaN with a payload.

On main, every case was a located -2 at its `ldloca`/`ldarga`. All five now match the x86 CLR in
Edge.
