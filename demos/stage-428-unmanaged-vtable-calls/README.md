# Stage 428 · Unmanaged vtable calls

Run `npm run demo -- stage-428-unmanaged-vtable-calls` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is phase 2a of #448 ([decision 0148](../../docs/decisions/0148-unmanaged-vtable-calls.md)). Every COM call in WinForms is a `calli` with the stdcall convention through a vtable slot, and decision 0078 counted 3,450 such sites. Before this stage, only two narrow shapes reached the browser host, and calls to guest `[UnmanagedCallersOnly]` slots weren't possible at all.

A `calli` with the stdcall or platform convention, whose operands all cross as words (decision 0107), now splits on the pointer at run time:
- **Below table 2's size:** a guest `[UnmanagedCallersOnly]` target, called with `call_indirect` through the call-site carrier. The target's lowered signature equals the call site's, so wrapper structs such as `HRESULT` pass unchanged.
- **Otherwise:** a host token, called through `standardwasm:native-call/<convention>:<abi>`. `native-call-host.mjs` resolves the token as a COM registry token (with the registry's receiver and vtable validation), or as a dynamic-library target, which includes a managed delegate's retained pointer (decision 0130). COM registry tokens now start at `0x10000000`, above every table slot.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Edge runs it through the Stage 74 host and must return its values:
- **`ComObjectThroughVtable`:** an IStream-like object built the way WinForms' COM-callable wrappers are. It's native memory whose first word is a vtable of `[UnmanagedCallersOnly]` statics (`AddRef`, `Release`, `Read` returning an `HRESULT` wrapper and writing through pointers), called through `delegate* unmanaged[Stdcall]` loads of its slots.
- **`PlatformConvention`:** `delegate* unmanaged<int, int>` stored as an `IntPtr` and called back.
- **`DelegatePointer`:** `Marshal.GetFunctionPointerForDelegate` of a capturing lambda, called through `delegate* unmanaged[Stdcall]`. The pointer is a host token, so the call goes guest → host → the delegate's entry → guest.

Stages 159, 307 and 357 now reach the COM registry through `native-call`. In 307, a cookie lookup whose output is `uint*` rather than `void**` compiles, because both are one pointer word.

Not covered yet: the host calling a guest slot it reads from a vtable (phase 2b, Stage 429), which GDI+ needs to read a managed `IStream`.
