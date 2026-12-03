# Stage 471 · Parameter addresses

Run `npm run demo -- stage-471-parameter-addresses` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Issue #317: taking an unmanaged pointer to a parameter (`&param`, which is `ldarga; conv.u`) was
reported as malformed IL (-1). `&local` already worked: the local gets a native frame cell on the
shadow stack, and every load, store and address of it uses that cell (Stage 132, #342). Parameters
now get the same cells:

- **int32, uint32 and bool parameters** use a four-byte word. Narrow parameter types keep their
  own frame types, so an I32 parameter is one of these three. A bool holds 0 or 1, so the low byte
  of its word is the CLR's byte and the upper bytes stay zero.
- **int64 and native-int parameters** already had word cells (#342); the stage covers int64 too.
- **Flat blittable struct parameters** use the struct's native layout. The argument is copied into
  the cell at entry, and later `ldarg`/`starg` use the cell, so writes through the pointer are seen
  by ordinary reads. Structs with nested struct fields stay a located -2.
- **`float` and `double` parameters** use four- and eight-byte IEEE cells (Stage 562).
- **Anything else**, such as a struct with nested struct fields, is a located -2 at the `ldarga`, not -1.

The fixture is an ordinary net10.0 library. Its cases read and write through `&param` for `int`,
`long`, a two-field struct and a mixed `long`/`int`/`double` struct. They also pass the address
to a callee, use an instance method's parameter, and check that the caller's arguments are
unchanged. `FloatParameter` reads a `float` parameter through `float*`; it was a located -2 until Stage 562.
All results match the x86 CLR in Edge.
