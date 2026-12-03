# Stage 563 · Char parameter spans

Run `npm run demo -- stage-563-char-parameter-spans` on Windows with the .NET 10 SDK, the x86 .NET
10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

`String.Split(char separator, int count, StringSplitOptions options)` starts with
`new ReadOnlySpan<char>(ref separator)` (`ldarga.s 1; newobj ReadOnlySpan<char>::.ctor(ref char)`).
Swarm G1 found this site on #329. It stopped 10 reached WinForms methods.

A one-element span over a char *local* already used a one-element character cell. The local, the
view and every alias read and write that cell. Parameters were excluded, so `&separator` was -2.
A parameter's cell now starts as the argument, and later `ldarg`/`starg` use the same cell. So the
view and the parameter stay one location, as on the CLR.

Cases:
- **SingleFromParameter:** the view's length and element.
- **ParameterWriteVisible:** after `value += 2`, the earlier view reads the new value.
- **CountSeparators:** Split's shape: the separator view is compared against a string's characters.

On main, all three were a located -2 at the `ldarga`. They now match the x86 CLR in Edge.
