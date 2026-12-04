# 0226 · Browser feature switches (EventSource off)

Status: accepted (lane A, #329/#232, WinForms-runs milestone #617; the coordinator asked for the faithful route)

## Context

WinForms startup builds strings with `DefaultInterpolatedStringHandler`, which rents from `ArrayPool<char>.Shared`.
`SharedArrayPool<T>.Rent` first reads `ArrayPoolEventSource.Log`, whose static constructor runs the `EventSource`
constructor. That reaches `EventSource.Initialize`, a method trap (#232: pins passed to the virtual
`EventProvider.SetInformation`). This was Stage 757's stop after Stage 797.

.NET's own browser-wasm apps never run that code. The WebAssembly SDK defaults `EventSourceSupport` to `false`, which
does two things:
- it writes the runtimeconfig property `System.Diagnostics.Tracing.EventSource.IsSupported=false`;
- it makes ILLink substitute every getter declared
  `[FeatureSwitchDefinition("System.Diagnostics.Tracing.EventSource.IsSupported")]` with `false`.

With the switch off, `EventSource`'s constructor returns before `Initialize`.

This compiler has no `AppContext.Setup` and reads no runtimeconfig, so `AppContext.TryGetSwitch` finds nothing and
`EventSource.IsSupported` stays at its default, `true`.

## Decision

The target is the browser, so the compiler applies .NET's browser default the way a published browser app gets it,
through the feature-switch definition:

- `FeatureSwitches.Disabled` lists the switches the browser-wasm SDK turns off. It contains exactly one:
  `System.Diagnostics.Tracing.EventSource.IsSupported`.
- A static `call` to a CoreLib getter whose property carries CoreLib's
  `System.Diagnostics.CodeAnalysis.FeatureSwitchDefinitionAttribute` naming a listed switch folds to `ldc.i4.0`. It
  goes through decision 0104's `IsaFolding`, which also prunes the `brtrue`/`brfalse` it feeds and the code that
  becomes unreachable.
- The switch is found by the attribute's argument (MethodSemantics getter → Property → CustomAttribute), never by
  member name. A CoreLib that renames the property keeps the behaviour; one without the attribute keeps its own
  runtime check.

Observable behaviour is that of .NET on the browser:
- `EventSource` objects construct without a name and are never enabled;
- `WriteEvent` does nothing;
- `ArrayPool<T>.Shared` logs nothing.

A desktop CLR run differs only if an `EventListener` or ETW session is attached, which a browser can't do.

Other switches the browser SDK changes (for example `UseSystemResourceKeys` when trimming) aren't applied: none is
needed yet, and each would be listed here with its SDK default.

## Evidence

- Stage 798: a user `EventSource` subclass compared with the x86 CLR running with `<EventSourceSupport>false</EventSourceSupport>`
  (the same switch). It checks `IsEnabled`, `Name` (null), and that writing an event does nothing. It runs in Node
  and Edge as a trapping build that fires no trap.
- Stage 757 (SystemEvents, Edge): the run no longer reaches `EventSource.Initialize`. It now stops in
  `SharedArrayPool<char>.Return` → `InitializeTlsBucketsAndTrimming` → `ConditionalWeakTable.Add` →
  `RuntimeHelpers.TryGetHashCode`.
