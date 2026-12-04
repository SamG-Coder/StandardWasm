# 0217 · EventArgs subclasses pass as EventArgs values

Status: proposed on the WinForms-compiles milestone (#329, #232), at the coordinator's request. It amends decision 0092's EventArgs representation. Stage 685 covers it, and it updates Stage 681.

## Problem

Every WinForms paint, input and layout event passes a subclass of `System.EventArgs` where `EventArgs` is the static type, for example `PaintEventArgs`, `MouseEventArgs`, `LayoutEventArgs` and `FormClosedEventArgs`. The handler sees `EventArgs` and downcasts: `((PaintEventArgs)e).Graphics`, or `e is MouseEventArgs m`.

Until now, a value typed `EventArgs` used the compiler-owned `EventArgsReference`: `ref null` of `EventArgsHeap`, a final struct `{ i32 }` that `new EventArgs()` and `EventArgs.Empty` allocate. An EventArgs subclass is an ordinary class layout whose parent is the class layout of CoreLib's `System.EventArgs`. Its Wasm struct isn't a subtype of `EventArgsHeap`. So passing a subclass where `EventArgs` is expected was first malformed (-1), and Stage 681 made it a located -2. In a trapping build, every such event would trap at run time.

## Decision

**A value typed `EventArgs` is `eqref`, like `Object`.**
- `ObjectLayouts.Representation(EventArgsReference)` is `ObjectReference`. `WasmBinary.ValueType` and `ValueWidth` write `eqref` for it.
- That covers every slot whose static type is `EventArgs`: parameters, locals, spill banks, fields, statics (`EventArgs.Empty`), return values, the `EventHandler` thunk's argument, and general-delegate thunk transport.
- `HeapType(EventArgsReference)` stays `EventArgsHeap`. `new EventArgs()` and `EventArgs.Empty` still allocate the compiler-owned struct, which is a subtype of `eqref`.

**A subclass is assignable to `EventArgs`.**
- `SignatureTypes.Assignable` accepts a class layout that `ObjectLayouts.DerivesFromEventArgs` where `EventArgsReference` is expected.
- `EventHandler.Invoke` (`InvokeDelegate`) checks its argument with the same assignability.
- The instance passes unchanged, as a Wasm subtype of `eqref`. It keeps its own fields and its identity, so `ReferenceEquals` holds and writes through a downcast reach the raiser.

**Downcasts are ordinary class casts.**
- `castclass`/`isinst` from an `EventArgs` value to a subclass is `ReferenceCastWasm.Emit`: `ref.test` and `ref.cast` against the subclass's heap, on the `eqref` source.
- A compiler-owned `EventArgs`, or another subclass, fails the test. `castclass` then raises `InvalidCastException` and `isinst` gives null, as on the CLR.

**Why `eqref` and not a subtype.** Making the subclass structs subtypes of `EventArgsHeap` would need `EventArgsHeap` to be non-final and to share a field prefix with class layouts. It would also need the EventArgs class layout's root to change in the recursive type group. `eqref` is already the representation of `Object` and of interfaces, so every place that handles an `eqref` source applies unchanged. Calls, thunks and cell casts go through `Representation`, so they need no special case.

## Semantics and boundaries

**Casts to `EventArgs` itself** (`castclass EventArgs` on an `object`, as WinForms' `Control.InvokeMarshaledCallbackDo` casts `_args[1]`, #232) are supported since the follow-up:
- The test (`ReferenceCastWasm.EmitEventArgs`) passes null and accepts either the compiler-owned struct (`ref.test` EventArgsHeap) or the EventArgs class layout's heap, which every subclass extends. The layout is found in the final registry at emission.
- Anything else raises `InvalidCastException` (`castclass`) or gives null (`isinst`).
- A value that may hold a runtime type descriptor is admitted, since the test matches no descriptor heap.

These are unchanged and still diagnosed:

- **Virtual calls on an `EventArgs`-typed receiver** (`e.ToString()`, `e.GetHashCode()`). They remain an unsupported root receiver in `VirtualDispatch.ObserveReceiver`, because a subclass may override Object's slots.
- **`GetType()` on an `EventArgs`-typed value.** Unchanged.

Other details:
- **Generic `EventHandler<TEventArgs>` and other delegate keys** (`PaintEventHandler`, `MouseEventHandler`) already use their declared parameter types through decision 0091's thunks. Their `EventArgs` parameters now transport as `eqref` too.
- **Code size.** `EventArgs`-typed locals and parameters move from `(ref null EventArgsHeap)` to `eqref`. No casts are added: reading an `EventArgs` value never needed `EventArgsHeap`'s field.

## Verification

- `npm run demo -- stage-685-event-args-subclass-events`. Two subclasses and a subclass of a subclass are raised through a multicast `EventHandler`. The handlers downcast with `is` and `castclass`, and a wrong downcast throws `InvalidCastException`. A protected virtual `On*(EventArgs)` override downcasts, and an `EventArgs`-typed field keeps the subclass. Every kernel matches the x86 CLR in Edge.
- **Stage 681:** its two former `Reject*` kernels (a subclass at an `EventArgs` parameter, and at `EventHandler.Invoke`) now compile and match the CLR.
- **Regression:** the EventHandler and delegate stages (164, 181, 204, 220, 221), the dispatch stages (643, 680) and the self-compile fixed point.
