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
    box arm. (The amendment below narrows this to the enum receivers.)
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

## Amendment: GetType() table traps (Stage 599)

The module's GetType() table (`RuntimeObjectTypes.Write`, written after the methods) binds a
runtime type identity for every class layout in reach. A layout that can't be bound (status -2)
used to end even a trapping build. Its location was the last method compiled, so the failure
looked like an untrapped -2 at an unrelated call site. For example, TaiwanCalendar's constructor
reported `GregorianCalendarHelper::.ctor` IL 0x46 or `RuntimeType.GetMethodBase` IL 2.

- **Trapping mode.** `AddTypeTrap` records a trap with method row 0, and the site is (owner,
  TypeDef row, -1). A compiler-made layout has no TypeDef, so its site row is minus the layout
  number. One example is an object array. The layout keeps its own table case, in the same
  most-derived-first position: `ref.test` of its heap type, then its trap's ordinal into
  `\0trapMethod`, then `unreachable`. Skipping the case would be wrong. The object would then match
  its parent's `ref.test` and GetType() would silently report the parent type. With its own case,
  each trapped layout names its own trap, and nothing approximates its type.
- **Location.** The table is whole-program output written after the methods. Before it is written
  the location is cleared to `[-1, 0, -1]`, so a strict-mode failure there no longer reports the
  last compiled method.
- **Messages.** A layout with a TypeDef reads
  `StandardWasm cannot give 'Ns.Type' (Assembly, TypeDef 0x02xxxxxx) a runtime type identity (StandardWasm status -2). GetType() on such an object fails.`
  A compiler-made layout is named as `an object array (compiler layout N)` or
  `a compiler-made layout (N)`.
- **Strict mode** still returns the -2.

**Type.FullName table traps.** The type-name table (`RuntimeTypeNames.Write`, also written after the methods)
could not format the FullName of a generic type (decision 0110; #580 now formats them, so this trap
remains only for a FullName that still cannot be formatted). That -2 ended trapping builds too, relocated
to the first FullName read. For example, CoreLib's `ThrowHelper.ThrowObjectDisposedException` IL 0x0C reads
`instance.GetType().FullName`. In trapping mode each such descriptor gets its own `ref.eq` case that stores its
trap's ordinal in `\0trapMethod` and runs `unreachable`. `AddNameTrap` records it with method row 0 and site
(owner, -1 - descriptor, -1), and the message names the type:
`StandardWasm cannot format the FullName of the generic type 'Ns.Box`1[System.Int32]' (StandardWasm status -2). Type.FullName on it fails.`
The table's other descriptors keep their names, and strict mode still returns -2 at the read site.

## Amendment: enum boxes trap per receiver (lane C2, #329, Stage 643)

A boxed enum in reach no longer makes the whole site trap. Only enum receivers reach the trap.
- **Interface sites (`IConvertible`, `IFormattable`, `ISpanFormattable`, `IComparable`):** the site keeps its class, String and primitive box cases. No arm accepts an enum box: box arms compare the element tag exactly, and an enum's tag (`BoxedEnums`) is never a primitive element. So an enum box falls through to the site's trap.
- **Root `Object` sites:** the site keeps its root arm. `VirtualDispatch` sets `EnumGuard`, and the dispatcher starts with a test that stores the trap's ordinal and runs `unreachable` for an enum box. That test runs ahead of the root arm, which would otherwise print the integer where the CLR prints the name.

Strict mode is unchanged: each such site is a located -2.

## Amendment (#232, swarm G1): generic type factories and unnamed layouts

The combined run at bcacd393 ended with an unlocated -2 after every method had compiled. A runtime generic type factory
(RuntimeGenericTypes) offers every reachable descriptor as a candidate argument. One of them had no closed runtime type
identity, and that one argument failed the whole build. In a trapping build such an argument now gets no case: asking the
factory for it reaches the factory's existing `unreachable` (no linked canonical descriptor) at run time. A strict build
still fails, now located at the generic definition's assembly (method row 0, IL -1).

A class whose name the trap formatter can't write still gets its GetType() trap, named by its assembly, TypeDef row and
compiler layout, instead of no trap. A strict build's GetType() table failure is located at the class's assembly.
