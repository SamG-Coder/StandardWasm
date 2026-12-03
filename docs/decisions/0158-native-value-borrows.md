# 0158 · Lending native-frame structs to `ref` parameters

Status: proposed in #329 (Claude, lane A). The coordinator assigned the site.

## Problem

`EventSource.WriteEventWithRelatedActivityIdCore` (CoreLib MethodDef 39732, the
`CDSCollectionETWBCLProvider` and `NativeRuntimeEventSource` write path) does this:

```csharp
Guid activityId = Guid.Empty, relActivityId = Guid.Empty;
ActivityTracker.Instance.OnStart(..., ref activityId, ref relActivityId, ...);   // IL 0x72
if (relActivityId != Guid.Empty) relatedActivityId = &relActivityId;
```

Taking `&relActivityId` puts the local in a native frame slot (Stage 132): every IL access and
every pointer see the same bytes in linear memory. A managed `ref` to that slot was -2, because
the managed byref ABI has no representation for linear memory.

## Rule

An `ldloca` of a native-frame struct local is **lent** to one call (`BorrowNativeValue`, record 482):
- it pushes a managed value cell loaded from the slot (`NativeAggregates.Load`);
- the consuming call's emitter writes the cell back to the slot right after `call`, before the
  call's result is stored and before any managed IL resumes.

The consumer's pc is kept in the `ldloca` operand byte's record, which has no IL entry. After
linking, the consumer must be a direct `Call`; anything else is -2 at the `ldloca`. A consumer
that does not link at all (for example, a value constructor whose receiver is the borrowed address,
Stage 213's `SideEffectDiagnostic`) is also reported at the `ldloca`, not at the call.

It is admitted only where the copy is exact:
- **Shape:** the address reaches the call through argument pushes only (loads, constants, other
  frame addresses, field reads, conversions).
- **No pointer during the call:** no pointer to the slot is derived before the call, and no branch
  returns from after the call to it or before it. A loop could otherwise re-enter with an earlier
  pointer still live. Field stores through the slot address (#343) are not pointers.
- **No exposed partial write:** the call is in no handler. For every clause protecting the call:
  - all records that name the local lie in that try range,
  - so the handler never names it,
  - and nothing enters the try from outside except at its start.

  A callee that throws therefore leaves no reachable read of the local.

The callee gets ordinary `ref` semantics on the cell. The slot holds the callee's final value when
the call returns, as on the CLR, and pointers derived afterwards see it.

## Also: explicit receivers through `ldflda`

An explicit-layout value's methods take their receiver by value (decision 0049; for example
`EventDescriptor.Opcode`). `ldloca s; call S::M` already passes the value. `ldflda F; <args>; call
S::M`, where `F` is an explicit value, now does the same (`EventMetadata.Descriptor.Opcode` through a
`ref EventMetadata`). Before, linking returned a malformed -1.

## Evidence

Stage 438 is an ordinary net10.0 library covering:
- EventSource's two `ref Guid` borrows followed by pointers;
- a struct read and written by the callee;
- a borrow inside a rethrowing try;
- an explicit receiver through a `ref` local;
- two rejects: a pointer taken before the call, and a borrow in a loop.

It matches the x86 CLR in Node and Edge. The EventSource write path then reaches
`EventProvider.WriteEvent` IL 0x15: a virtual `EventWriteTransfer(ref EventDescriptor, …)`.
