# Stage 881: thread-static values

WinForms' paint path addresses a thread-static struct: `ControlPaint.GetFocusPen` (System.Windows.Forms MethodDef 19884)
runs `ldsflda t_focusPenColor; call Color::GetBrightness` and `ldsflda t_focusPenColor; call Color::ToArgb`, where
`t_focusPenColor` is a `[ThreadStatic] System.Drawing.Color`. That address was a located -2.

The attribute was not the cause. `StaticFieldMetadata` already treats a thread-static as an ordinary static on this
one-thread target, and an ordinary static `Color` failed the same way. A mutable static struct whose address is taken took
the native aggregate path, and `Color` keeps its name as a `string`, which has no native layout.

**Value cells for managed structs.** An addressed mutable static struct that holds a managed reference now takes a GC value
cell, as readonly aggregates and `Nullable<T>` statics already did. Once the field is addressed, every load, store and
address goes through the cell, so calls on the address and stores through a `ref` local change the field itself. No pointer
can reach such a struct, so the cell is its only storage. Blittable structs keep the native path. Decision 0236 records
both rules, and what must change if a module ever runs a second managed thread.

The cases address a thread-static `Color` and an ordinary static `Color`. They mutate a thread-static and an initialized
static struct holding a `string`, through calls, a copy and a `ref` local. They also keep blittable, scalar (`ref` and
`Interlocked`) and reference thread-statics on their existing paths. The strict parity harness runs every case in Edge, and
seven match the x86 CLR. Before this stage, both `Color` cases stopped at their own `ldsflda` (for example `[0, 9, 24]`). They
now compile past it and stop at a recorded, unrelated site: `String.Join`'s span conversion (CoreLib MethodDef 2602, IL
0x10), which `Color`'s members reach. `Probe.Colors` then runs both in one decision 0180 trapping build in Edge, which
matches the CLR without reaching a trap:

```powershell
npm run demo -- stage-881-thread-static-values --no-rebuild
```
