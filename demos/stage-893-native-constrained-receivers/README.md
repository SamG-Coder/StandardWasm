# Stage 893 · Constrained calls on native frame receivers

Lane D, #232, on the paint path. `LinearGradientBrush(RectangleF rect, ...)` (System.Drawing.Common, MethodDef
0x06000944) was -2 at IL_005B in the reference app's trap list. It passes `&rect` to `GdipCreateLineBrushFromRect`, so the
parameter lives in a native frame slot. Its argument check formats the same parameter, `rect.ToString()`, which C#
emits as `ldarga 1; constrained. RectangleF callvirt ToString`.

Stage 892 (decision 0237) already made that `ldarga` the slot's native address, and a constrained call to a value
type's override resolves to a location-receiver call. NativeReceiverCalls then binds the override's linear-memory
body, but registering that body failed for an override:
- the native key went through `MethodCompiler.Register` without `allowVirtual`, so a virtual method (an override of
  `Object.ToString`) was rejected;
- it also had no receiver type for the override's shape.

Both are now passed, as the location-receiver registration already does ([NativeReceiverCalls.cs](../../src/PortableCompiler/NativeReceiverCalls.cs)).
A value type's override is final, because value types are sealed, so that body is the one the CLR runs.

## Kernels (`Probe`, an ordinary net10.0 library)

| Case | What it checks |
| --- | --- |
| `FieldFormatting` | a `ToString` override that reads int fields of the native slot, through the error path's constrained call |
| `GetterFormatting` | an override that calls a getter on the same receiver |
| `Valid` | the ordinary path: the native slot holds the argument the caller passed |

The runner builds `Probe.All` in trapping mode (decision 0180) and runs it in Edge, which must return the x86 CLR's
value. Before this change it reached a trap at `Check` IL_000A, the constrained call.

```
npm run demo -- stage-893-native-constrained-receivers --no-rebuild
```

## Not covered

`RectangleF.ToString` itself formats floats, which goes through CoreLib's `Number.FormatFloat`. That's still -2 at IL_00E0
(the NumberBuffer constructor), a separate gap. LinearGradientBrush only reaches it on its invalid-rectangle error path.
