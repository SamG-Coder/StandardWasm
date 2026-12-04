# Stage 689 · Boxed value types behind interfaces

Run `npm run demo -- stage-689-boxed-struct-interfaces` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH`
at it.

Before this stage, a boxed `List<T>.Enumerator` could reach `IEnumerator<T>`. `foreach` over an `IEnumerable<T>`
does that, as do WinForms' layout and control collections. Interface dispatch had no case for it, so calling
`MoveNext` hit `unreachable`, an unlocated crash. Swarm G4's design (#232) has two parts.

**Dispatch (`VirtualDispatch.ExpandAggregateBoxes`).** Every value type that reachable code boxes (the aggregate box
plan) gets an arm at each interface dispatch site whose interface it implements. The arm is bound wherever the box
happens, so a box that reached the interface by any route dispatches.
- The arm tests the aggregate box and its canonical descriptor.
- It then calls the value type's own implementation, with the box's cell as the receiver
  (`AggregateBoxing.DispatchArm`). That is the value-location variant, keyed as constrained calls key it.
- `MoveNext` therefore advances the boxed copy and leaves the original struct alone, as on the CLR.
- Root `ToString`, `Equals` and `GetHashCode` sites get the same arm, but only when the value type overrides the
  slot itself.
- A value type whose implementation can't be bound (an inherited `ValueType` body, or an uncompilable method) falls
  through to the site's located trap in a trapping build. A strict build keeps its previous behaviour.

**Verification (`AggregateBoxAssignments`).** `box` is already typed as the interface when its only consumer is a
store or `ret` of that interface. A box passed as the last argument of a linked `call` or `newobj` (WinForms'
`ToolStripPanelRowControlCollection` shape, Stage 755) is now verified the same way, against
`BundleConstraints.Implements`.

The fixture covers:
- `List<int>` and user `Countdown` enumerators, returned, passed to a constructor, stored in an interface field,
  and through non-generic `IEnumerator`;
- `foreach` over `IEnumerable<int>` for `List` and `HashSet`;
- that a box is a copy;
- root `ToString` and `GetHashCode` on a boxed overriding struct.

The x86 CLR runs the same DLL as the oracle, and Edge must match its 10 results.

Not covered yet:
- a box used straight from the stack, as in `box; dup; callvirt`. Release C# emits that for `IEnumerator<T> e = s;`
  when the local is optimized away. The box then stays `Object` on the verifier's stack and the call is a located
  -2. Typing such boxes needs the box itself to carry its value type.
- `Dictionary<TKey,TValue>` through `IEnumerable<KeyValuePair<,>>`, which is interface dispatch over the
  `Dictionary` class itself, plus a CoreLib NLS pin on its `Keys` path. Those are separate stops.
