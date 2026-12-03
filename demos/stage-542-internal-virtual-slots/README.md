# Stage 542 · Internal virtual slots

Run `npm run demo -- stage-542-internal-virtual-slots` on Windows with the .NET 10 SDK, the x86 runtime,
Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively
and set `STANDARDWASM_COMPILER_PATH`.

`EventProvider.WriteEvent` IL 0x15 calls `m_eventProvider.EventWriteTransfer`. That is an `internal virtual`
slot on `EventProviderImpl`, and its first parameter is `in EventDescriptor`. Three things stopped that call:
- **Internal overrides.** Virtual slot selection accepted only public overrides, plus family overrides of a
  family slot. C# emits `internal virtual` as an assembly-access method with `CheckAccessOnOverride` (strict).
  An equally accessible method with the same name and signature in the slot's own assembly overrides it,
  because the slot is accessible there (ECMA-335 II.10.3.2). `private protected` (FamANDAssem) follows the
  same rule. Across assemblies, whether a strict internal slot is reachable depends on InternalsVisibleTo,
  which is not modelled, so that case stays a located -2.
- **`in` parameters.** C# encodes `in T` on a virtual or abstract method as `modreq(InAttribute) T&`. The
  signature reader accepted that modifier only on a byref return (`ref readonly`). A byref parameter now
  takes it too. Read-only is a compiler rule the CLR doesn't enforce, so the slot is an ordinary managed byref.
- **Modifiers in override matching.** Signature matching treated a modifier as an unknown element and
  reported "no match". The override was then skipped and the base body ran, which is wrong. Custom modifiers
  are part of the signature (ECMA-335 II.7.1.1), so both sides must now carry the same modifiers, in order,
  naming the same resolved type.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return
its value for each kernel:
- **Internal overrides:** `internal` and `private protected` overrides, plus a class that keeps the base body.
- **`in` slots:** a public and an internal virtual slot with an `in` parameter.
- **`WriteTransferShape`:** EventWriteTransfer's exact signature, with `Guid*` and `EventData*` arguments
  over a `stackalloc` buffer.
