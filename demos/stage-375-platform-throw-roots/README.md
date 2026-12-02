# Stage 375 · Platform throws in root-publishing frames

Run `npm run demo -- stage-375-platform-throw-roots` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the self-hosted compiler with `npm test` first.

Decision 0104 lowers `newobj <platform exception>::.ctor; throw` to a fixed typed throw when the
type is ArgumentException, ArgumentNullException, ArgumentOutOfRangeException or
InvalidCastException. Decision 0106 publishes a frame's managed roots only in methods that can
reach a collection, and it computes per-instruction liveness for each traced slot. That liveness
pass treated the lowered throw as an instruction that falls through. A method whose last
instruction was the lowered throw therefore stepped past the end of its body. The compiler
rejected it with -2 at IL -1. The unchanged WinForms app hit this first, in
`System.Value::ThrowInvalidCast` (#232). The lowered throw now ends its block, just like `throw`
and `ret`.

The stage covers a second decision 0106 gap as well. When a constructor can't collect, `newobj`
enters no root frame. The allocation still stored the new object into that frame's last slot,
which is root-stack index -1 when nothing else is published, so the module trapped with "table
index is out of bounds" at run time. The object now gets a root slot only when the call publishes
roots. Nothing can observe it before a non-collecting constructor returns it.

The fixture is an ordinary .NET Standard 2.0 library. An instantiated finalizable type turns on
finalizer tracking. Every guard method ends in a lowered platform throw and keeps a reference
live across a call that may collect. The x86 CLR runs the library as the oracle, and Node and
Edge must return its value for every kernel:

- an object from a non-collecting constructor held across `GC.Collect()` and
  `GC.WaitForPendingFinalizers()`. It trapped before the second fix.
- an ArgumentNullException guard, taken and not taken. Its call devirtualizes, so it publishes
  no roots. It is the control case.
- an ArgumentOutOfRangeException guard whose reference parameter is read after
  `GC.Collect()` and `GC.WaitForPendingFinalizers()`, taken and not taken
- an ArgumentException guard that collects before it reads its reference, with a typed catch
- an InvalidCastException guard (the shape of `System.Value::ThrowInvalidCast`) that collects
  before its virtual call, with a typed catch

Without the liveness fix, the compiler rejects the four collecting guards with -2 at IL -1 in
the guard method. Without the allocation fix, every kernel that holds a reference across the
collection traps.

The throw keeps decision 0104's semantics. A typed catch sees the CLR's type, but not its
Message or ParamName.
