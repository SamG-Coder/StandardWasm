# Stage 808 · Native int references

`Control.WmWindowPosChanging` passes `ref pos->x`, `ref pos->y`, `ref pos->cx` and `ref pos->cy` of a native `WINDOWPOS*` to `ActiveXUpdateBounds(ref int, ref int, ref int, ref int, flags)` (#232, @0x8b). That passes unmanaged pointers where managed `ref int` arguments are expected, which is valid but unverifiable IL. The site was -2, so the whole method trapped on every `WM_WINDOWPOSCHANGING`, even though only ActiveX controls reach the call.

**Native `ref int` arguments.** Stage 678 already passed a native pointer to a writable `ref byte` as a byte location with a null owner. A native integer passed to a `ref int` parameter is now passed the same way, as an `Int32Location` with a null owner. Its reads and writes already go to linear memory (#273). Because `ref int` parameters are common (`out int`), a call turns the module's native views on only when the caller also holds a native pointer in a local or parameter.

`Probe.All` calls an ordinary library method that reads and writes four `ref int` parameters. It passes fields of a struct reached through a pointer, as WINDOWPOS is, then stackalloc'd ints, then array elements and a local. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-808-native-int-references
```
