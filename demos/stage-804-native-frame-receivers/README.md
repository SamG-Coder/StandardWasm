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

Only an address that the call consumes at once took this path, which covers getters like `rect.Size`.

Stage 892 replaced that copy. Every `ldloca` of a native struct local not lowered otherwise is now the slot's own native
address, and an instance member called on it gets NativeReceiverCalls' linear-memory body. That reads and writes the
slot itself, so it's exact for mutating members too, and for getters that return a span into the receiver.
A copy is exact for neither.

The fixture is an ordinary net10.0 library:

- **ReadOnlyMembers:** fills a `Rect` through a pointer, then reads `Width` and `Size` from it. It matches the x86 CLR
  in Edge.
- **MutatingMember:** calls `Inflate(3)`, which writes the receiver. Before Stage 892 it was a located -2 at its
  `ldloca` [IL_0010]. It now matches the x86 CLR in Edge.
