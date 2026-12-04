# 0236 · Thread-static fields on one thread

Status: proposed by lane G of #329/#232, Stage 881. It records the storage rule that `StaticFieldMetadata` already applied to
`[ThreadStatic]` loads and stores, and extends the addressed-static value cells (used for readonly aggregates and
`Nullable<T>`) to mutable structs that hold managed references.

## Context

WinForms' paint path keeps per-thread caches in `[ThreadStatic]` fields. `ControlPaint.GetFocusPen` (System.Windows.Forms
MethodDef 19884) reads `t_focusPenColor`, a `System.Drawing.Color`, through `ldsflda; call Color::GetBrightness` and
`ldsflda; call Color::ToArgb`. That address was a located -2. The cause was not the attribute: an ordinary static `Color`
failed the same way, because a mutable static struct whose address is taken went to the native aggregate path, and `Color`
holds its name as a `string`, which has no native layout.

## Decision

- **A thread-static is an ordinary static.** A StandardWasm module runs managed code on one thread (decisions 0113, 0144,
  0172; `Thread.Start` is a located error). The only thread that can observe the field is the one that owns the module's
  globals, so one global per field is exactly the CLR's per-thread slot for that thread. Each module instance starts with
  zeroed globals, as a new CLR thread starts with zeroed thread statics.
- **An addressed mutable struct that holds a managed reference uses a value cell.** It joins readonly aggregates and
  `Nullable<T>`: once addressed, every load, store and address of the field goes through one GC cell, so calls on the
  address and stores through a `ref` local change the field itself. No pointer can reach such a struct (C# rejects `&` of a
  managed type), so the cell is its only storage. Blittable mutable structs keep the native aggregate path, because a pointer
  may reach them.

## If threads arrive

If a module ever runs a second managed thread (Wasm threads with shared memory, or a worker that shares the module's
globals), this rule stops being exact. Thread statics would then need per-thread storage (a thread-local block indexed by the
thread's identity, or per-agent globals), and the compiler must diagnose `[ThreadStatic]` access until that exists. The
`ThreadStaticAttribute` check in `StaticFieldMetadata.IsSupportedAttribute` is the single place to change.

## Verification

Stage 881 runs in Edge against the x86 CLR. These cases compile strictly and match: a thread-static and an initialized static
struct with a `string`, mutated through calls, a copy and a `ref` local; and blittable, scalar and reference
thread-statics. The `[ThreadStatic] Color` and ordinary static `Color` cases compile past their `ldsflda`. Strictly, they stop
at an unrelated recorded site, `String.Join`'s span conversion (CoreLib MethodDef 2602, IL 0x10). One trapping build of both
matches the CLR without reaching a trap.
