# 0236 · Native struct locals pass their own address

Status: adopted in Stage 892 (lane D, #232). Agreed with G1b, whose Stage 873 builds on it.

## Problem

A struct local whose address escapes as a pointer lives in a native frame slot for the whole frame (decision 0071,
`NativeFrameWasm`). Its other `ldloca` uses had a fixed list of lowerings:
- immediate initialization or field reads;
- one straight-line field store (#343);
- a copy lent to one call (decision 0158);
- Stage 804's value copy for a getter consumed at once.

Anything else was a located -2.

WinForms' `FontCache.Data.FromFont` doesn't fit that list. It sets CsWin32's `logFont.FaceName = name` before
`CreateFontIndirect(&logFont)`, and reads `logFont.FaceName` back as a span. `FaceName` reaches the face-name fixed
buffer through `MemoryMarshal.CreateSpan`. So the span must view the slot itself: a copied receiver gives a span over
the copy, and a later write through `&logFont` wouldn't be seen.

## Rule

- **Default lowering.** When none of the earlier lowerings applies, `ldloca s` of a native struct cell is the slot's
  native address (`LoadFrameLocation`, Native). The local lives there for its whole lifetime, so this address *is* the
  local.
- **Order.** The rule comes before Stage 804's value receiver.
- **Consumers.** Typing decides each consumer:
  - a value-type instance member gets NativeReceiverCalls' linear-memory body;
  - a field store or load goes through decision 0071's `p->F`;
  - any consumer with no native form is diagnosed there.
- **Factory spans.** `MemoryMarshal.CreateSpan<T>`/`CreateReadOnlySpan<T>(ref T, int)` for char, byte/bool and writable int
  spans lowers to `Span<T>(ref T, int)`'s `LocationAsSpan` record, because that is the factories' whole body.
  - When the reference is a native address, the result is the `Span<T>(void*, int)` native view.
  - That's how `__char_32.AsSpan()` works on a linear-memory receiver.

## Why it's exact

There is no copy. The callee, the native code that received `&s`, and every later `ldloca s` all read and write the same
bytes, as on the CLR. A write followed by a throw is visible too.

## Consequences

Four cases that were diagnosed to avoid losing a write on a copy now compile and match the x86 CLR:
- Stage 804's `MutatingMember` (`rect.Inflate(3)`);
- Stage 379's conditional store (`p.A = c ? 1 : 2` before `&p` escapes);
- the same shape in Stage 422;
- Stage 637's computed getter (`width * height`).

The native view rejects a negative length with ArgumentOutOfRangeException. The CLR's `CreateSpan` doesn't check it,
and its span is then unusable.

## Not covered

A struct local whose address never escapes stays a managed value, and a managed fixed buffer's per-element slots can't
back a span. G1b's Stage 873 makes a local whose type holds a char fixed buffer a native cell whenever its address is
taken, so it uses this rule too.
