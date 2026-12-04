# Stage 804 · Instance members on native frame structs

Run `npm run demo -- stage-804-native-frame-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

WinForms' `TextExtensions.MeasureText` (a startup row on #232, IL_00cc) passes `&rect` to `DrawTextEx`, then returns
`rect.Size`. Because the local's address escapes as a pointer, `rect` lives in a native frame slot in linear memory.
`ldloca rect; call RECT::get_Size` then had no lowering and was a located -2.

Decision 0049 compiles a value-type instance method with a read-only receiver: the caller passes the receiver's
current value. For a native struct local, that value is now loaded from its slot (`ValueOperands.LowerNativeReceiver`),
which is exact for any read-only member.

Only an address that the call consumes at once takes this path, which covers getters like `rect.Size`. A
constructor, a field store through the address (Stage 379) or a member called with arguments stays diagnosed.
None of them can lose a write on a copy.

The fixture is an ordinary net10.0 library:

- **ReadOnlyMembers:** fills a `Rect` through a pointer, then reads `Width` and `Size` from it. It matches the x86 CLR
  in Edge.
- **MutatingMember:** calls `Inflate(3)`, which writes the receiver. It stays a located -2 at its `ldloca`
  [IL_0010], which the runner checks.
