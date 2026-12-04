# 0215 · Borrows of a native-frame struct whose pointers are all transient

Status: accepted for the WinForms-compiles milestone by the coordinator (#329, lane C2). It amends
[decision 0158](0158-native-value-borrows.md).

## Problem

WinForms' message loop is `Application.LightThreadContext.FPushMessageLoop`. The same loop
(`ComponentThreadContext.LocalModalMessageLoop`) runs modal dialogs. It passes a `MSG` local to native
code and to managed code in the same loop:

```csharp
MSG msg = default;
while (PeekMessage(&msg, HWND.Null, 0, 0, PM_NOREMOVE))
{
    if (!FContinueMessageLoop(reason, &msg)) return true;
    GetMessage(&msg, HWND.Null, 0, 0);
    ...
    if (!PreTranslateMessage(ref msg)) { TranslateMessage(msg); DispatchMessage(&msg); }
}
```

Taking `&msg` puts the local in a native frame slot (Stage 132). Decision 0158 lends the slot to each
`ref msg` call as a managed copy and publishes the copy back after the call. 0158 rejects the borrow
when a pointer to the slot is derived before the call, or when a branch can return to or before it. A
loop could otherwise reach the call with an earlier pointer still live, and code using that pointer
during the call would see the slot, not the callee's copy. So `FPushMessageLoop` @0x7E and
`LocalModalMessageLoop` were located -2 sites. As traps, `Application.Run` traps as soon as it starts
pumping.

## Rule

A pointer to the slot is **transient** when its derivation (`ldloca s; conv.u`) reaches one direct
call, through argument pushes, arithmetic on those pushes and calls that consume only temporaries. That
call must not be the borrowing call, and its callee must keep no copy of the pointer past its return.
That holds for:

- a static PinvokeImpl method, or CsWin32's `SetLastError = true` wrapper around one (decision 0186's
  `ForwardingLeaf`). This is decision 0186's premise: a P/Invoke callee keeps no pointer past its
  return.
- a managed method whose pointer parameter is only tested (`brtrue`/`brfalse`, or compared with null
  through `ldc.i4.0; conv.u`) or read through (`ldfld`). It is never stored, passed on or
  address-taken, and the method has no exception clauses. `FContinueMessageLoop` only compares its
  `MSG*` with null.

When every pointer to the slot is transient, 0158's two pointer conditions are dropped for that slot.
These are "no pointer derived before the call" and "no branch back to or before the call". The
exception-region conditions stay. `TransientFramePointers.All` checks this.

## Why it is exact

- A transient pointer exists only as an argument of its one call, and nothing keeps it after that
  call returns.
- A borrow is a different call. So when a borrow starts, on any path and in any loop iteration, no
  pointer to the slot exists. The callee's copy is the only view of the value during the call.
- The copy is published before managed IL resumes, as in 0158. The next pointer derivation then sees
  the callee's writes, as on the CLR.
- A P/Invoke that calls back into managed code (`DispatchMessage` running a window procedure) runs
  while no borrow is active. The slot is then the only copy.

Still -2: a callee that stores, passes on or takes the address of the pointer (Stage 662's
`RejectKeptPointer`), a pointer that reaches a virtual or indirect call, and any derivation the walk
can't follow.

## Evidence

Stage 662 is an ordinary net10.0 library that runs `FPushMessageLoop`'s shape:
- `&msg` goes to P/Invokes (`memcpy` fills and reads the slot) and to a managed null test.
- `ref msg` goes to two managed callees inside the loop, which filter and rewrite fields.

Its results match the x86 CLR in Edge. A loop whose managed callee keeps the pointer stays diagnosed.

## Amendment: native-forwarder borrows and ComScope out-parameters (lane C2, #329)

WinForms' `ComponentManager.FPushMessageLoop` (IL 0x100) and `ComponentThreadContext.GetMessageLoopInternal` (IL 0x43) still
stopped after decision 0215.

- **Native-forwarder borrows.** `FPushMessageLoop` passes `&msg` to the COM `FPreTranslateMessage` call. The pointer reaches
  managed code through ComWrappers, so it is not transient. It also borrows `in msg` for CsWin32's
  `TranslateMessage(in MSG)`. That callee only pins its argument and calls one P/Invoke:
  `ldarg.0; stloc P; ldloc P; conv.u; call TranslateMessage(MSG*); ret`. While such a borrow lasts no managed code runs,
  and the native callee holds no earlier pointer to the slot (decision 0186's premise). So no other pointer to the slot
  can be used during it, and the borrow is exact wherever the slot's other pointers go, as for a pure field getter.
  - `TransientFramePointers.NativeForwarder` accepts a static managed method whose straight-line body has only argument
    and local loads, local stores, conversions, constants, `sizeof`, `pop`, `ret`, and exactly one call. That call is to
    a static PinvokeImpl or CsWin32's SetLastError wrapper around one.
  - The exception-region rules still apply.
  - `BorrowingCall` also counts `sizeof` as a constant argument push.
- **ComScope out-parameters.** `GetMessageLoopInternal` passes `ComScope<IMsoComponent>`'s `T**` conversion,
  `&scope._value`, to the managed `FGetActiveComponent`. Decision 0165's native field pointer already covers that body
  (`ldflda _value; AsRef<nint>; AsPointer<nint>`). Its return type `!0**` did not read as a native word, because a pointer
  to a bare generic variable had nothing to bind. `PointerSignatures.ReadStorage` now gives a pointer to a pointer to a
  generic variable `Native`.

Stage 662 adds two kernels:
- `NativeForwarderBorrow`: a message loop whose `&msg` is kept by a managed callee, and whose `in msg` borrow reaches a
  memcpy forwarder.
- `ScopeOutParameter`: a CsWin32-shaped `ComScope<T>` filled through `T**` by a managed virtual method, and disposed
  through `(T**)this` in a `finally`.
