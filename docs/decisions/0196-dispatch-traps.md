# 0196 · Dispatch traps

**Status:** accepted. This extends decision 0180 (located run-time traps), at the coordinator's
request (#329) that every -2 be trappable. G4, which owns dispatch, agreed the interface on #329.

## Problem

`VirtualDispatch.Expand` binds each virtual call site's receiver cases after the methods are
emitted. Its located -2s end a trapping build. Examples: a receiver that isn't proven exact, a
descriptor-widened `Type` receiver, a boxed-enum slot, a target that won't bind, or mismatched
slot signatures. The site's caller can't simply become a decision 0180 stub: `Add` deduplicates
sites by (target, receiver, declared type) across callers and records only the first caller, so
the dispatcher is shared.

## Decision

In trapping mode (`CompileBundleTrapping`) the unit is the site's dispatcher function.

- **Recording.** A located -2 while expanding a site records a site trap: `TrapSite`, then
  `MissingAssemblyStubs.AddSiteTrap`, deduplicated by caller and IL offset. Expansion skips the
  receiver type or box that failed, or the whole site when the failure is site-wide.
- **What still binds.**
  - With only a host-object receiver in reach (EventArgs, a delegate, Module, Assembly), the root
    `Object` fallback is dropped, but allocated classes still bind their cases.
  - With a boxed enum in reach, the whole site traps: an enum box must never reach a primitive
    box arm.
- **The dispatcher.** It keeps every case that bound. Its fallthrough, previously a bare
  `unreachable` for receivers no allocation could produce, first stores the site trap's ordinal
  in the exported `\0trapMethod` global, then traps.
- **Reporting.** A site trap shares the ordinal space and the `warnings`/`messages` report with
  method traps. Its record names the caller method, the caller as the site, and the call's IL
  offset. `Find` never matches it, so it never stubs the caller. The message reads:
  `StandardWasm cannot dispatch the virtual call to 'System.Object::ToString' (System.Private.CoreLib, MethodDef 0x06000705) at IL_0006 of 'DispatchTraps.Probe::ReceiverToString' (DispatchTraps, MethodDef 0x06000008) for some receiver types (StandardWasm status -2). The call fails when it reaches one.`
- **Unchanged.** Strict mode, and every other status (-1, -3, -4), behave exactly as before.

## Difference from method traps

A method trap throws a managed InvalidProgramException. A dispatch trap is a Wasm trap
(`unreachable`), because the dispatcher is raw Wasm emitted after the methods, with no managed
throw sequence. Managed handlers can't catch it, so it stops the run. The host names it through
`\0trapMethod`, as for a method trap. It never approximates. It is never caught as a feature
probe.

## Interface with G4

G4 owns making specific dispatches supported, for example a descriptor receiver whose slot is
CoreLib's root `Object.ToString` (`Exception.GetClassName` IL 6). G4 adds a site field at index 12
(`SiteWidth` 13) for that exemption. Site traps live in their own table (`trapOrdinals`), so they
add no site field.
