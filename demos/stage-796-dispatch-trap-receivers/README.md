# Stage 796 · Dispatch traps name their receiver, and trap it ahead of base arms

Run `npm run demo -- stage-796-dispatch-trap-receivers` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge.

A trapping build (decision 0196) keeps a virtual call site's receiver cases that bind. A receiver whose case fails
reaches the site's trap. This stage covers two changes (lane A, #232):

- **The message names the first failing receiver.**
  - Before: "…for some receiver types (StandardWasm status -2)…", which didn't say which class to fix. That was the
    case for WinForms' RefCountedCache rows, and finding the receiver needed a native rebuild with logging.
  - Now: "…for some receiver types, first 'NS.Type' (Assembly, TypeDef 0x…) (StandardWasm status -2)…", when the
    failure is per receiver. This applies when binding the override, binding its signature shape, matching the
    signature, or finding a variant interface slot.
- **The failing receiver traps; it no longer runs its base class's override.**
  - The dispatcher tests class cases children first with `ref.test`, which accepts subclasses. A dropped `Bird` case
    therefore let a `Bird` pass the `Animal` arm and silently run `Animal.Clone`.
  - A failing class receiver now gets a trap case in its place, tested before any base-class arm.

[Fixture](Fixture/Probe.cs): `Bird.Clone` is a covariant-return override (C# 9) of `Animal.Clone`, whose case doesn't
bind yet.
- **Strict build:** the call is a located -2.
- **Trapping build:** one trap, whose message names `DispatchTrapReceivers.Bird`.
- **Edge:** `CloneLegs(0)` matches the x86 CLR (4). `CloneLegs(1)` stops at trap 1 where the CLR returns 2; before
  this change it returned 4.
