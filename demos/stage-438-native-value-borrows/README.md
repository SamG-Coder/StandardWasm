# Stage 438 · Lending native-frame structs to `ref` parameters

Run `npm run demo -- stage-438-native-value-borrows` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

A struct local whose address escapes as a pointer (`&s`) lives in a native frame slot. CoreLib's
`EventSource.WriteEventWithRelatedActivityIdCore` also passes such locals (`Guid`s) by `ref` to a
managed method (`ActivityTracker.OnStart`). Decision 0157 lends the callee a managed copy and writes
it back to the slot as soon as the call returns. It does this only when no pointer to the slot can
exist during the call, and when a throw out of the callee cannot expose a partial write.

It also passes an explicit-layout field reached by `ldflda` to a method as its by-value receiver
(`EventMetadata.Descriptor.Opcode` through a `ref EventMetadata`). Before, linking returned a
malformed -1.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge
must return its value for each kernel:

- `BorrowedGuids`: two `ref Guid` borrows, then both addresses published as pointers
- `BorrowedPair`: a struct read and written by the callee, then read through a pointer
- `BorrowInsideTry`: a borrow inside a `try` whose handler only rethrows
- `ExplicitReceiver`: getters and a method on an explicit-layout field, through a `ref` local

`RejectPointerBeforeCall` (a pointer exists during the call) and `RejectBorrowInLoop` (a loop
re-enters after the pointer escapes) must be diagnosed (-2).
