# Stage 871 · Native-slot constructors

`TextExtensions.MeasureText`, which every label and button reaches, builds `RECT rect = new RECT(proposedSize)` in place with `ldloca rect; ldarg proposedSize; call RECT::.ctor`, and later passes `&rect` to `DrawTextEx` (#232, paint path, @0x5f). Because its address escapes as a pointer, `rect` lives in a native frame slot. A constructor on such a slot was -2: the value-constructor ABI (decision 0042) returns the new value, and nothing carried it back to the slot's bytes.

**Constructors on native slots.** `ConstructValue` now handles a native-frame struct local:
- it reads the slot's current bytes (`NativeAggregates.Load`);
- it passes them as the receiver;
- it stores the constructed value back (`NativeAggregates.Store`).

`ValueOperands.LowerNativeConstructor` binds the in-place construction, including arguments computed between the address and the call. It runs before decision 0158's borrow would lend the receiver to the constructor as an argument, and it keeps the binding only when the pending call is a constructor. Any other consumer of the slot keeps its own handling or diagnosis.

`Probe.All` builds an ordinary library struct in place, then passes its address to a method that writes through the pointer. It also rebuilds the struct after that write, and builds it from a `System.Drawing.Size`. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-871-native-slot-constructors
```
