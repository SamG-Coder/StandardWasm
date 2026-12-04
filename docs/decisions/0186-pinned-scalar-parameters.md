# 0186 · Pinned scalar byref parameters passed to P/Invokes

Status: proposed in #329 (Claude, swarm G3). It extends [decision 0145](0145-pinned-character-parameters.md)
from `ref char` to the integer cells.

## Problem

CoreLib's and the Windows Desktop assemblies' LibraryImport stubs pin `ref`/`out` scalar
parameters and pass the pointer to the P/Invoke:

```csharp
static int GetLocaleInfoInt(string localeName, uint type, ref int value)
{
    fixed (int* __value_native = &value)
    fixed (char* __localeName_native = &Utf16StringMarshaller.GetPinnableReference(localeName))
        return __PInvoke(__localeName_native, type, __value_native);
}
```

The locals signature holds `int32& pinned` (also `uint32&`, `int64&`, `uint64&` and `native int&`).
The compiler rejected every such method at method level (`SignatureTypes`: pinned local of an
unsupported kind). In the WinForms reference closure, 57 methods were rejected at method level
this way, and 29 more stopped in such a callee. Examples: `Interop.Globalization.GetLocaleInfoInt`,
`Kernel32.GetProcessTimes`/`QueryUnbiasedInterruptTime`/`ReadFile`, `Ole32.CoGetContextToken`,
`Winsock.getsockopt`/`ioctlsocket`, `Bitmap.LockBits`.

A scalar location is the pair (traced owner, element index):

- **The location's own vector:** `Ints`, `Longs` or the native vector. That's an array element,
  or the one-element frame cell of an address-taken local.
- **A field projection:** decision 0085 / `ValueFieldProjections`, for a class or struct field.

None of these has a linear-memory address.

## Rule

A pinned scalar local is typed as a native pointer, like a pinned `char&`. `ScopedCharacterPins`
applies decision 0145's thunk-mode match unchanged:

- **The pin:** the pinned local is stored once from a scalar location loaded from an argument or
  local (`ldarg; stloc`). It is read once, as `ldloc; conv.u`, optionally through one native
  pointer local that is read once. It is cleared only by the `ldc.i4.0; conv.u; stloc` unpin after
  the call.
- **The call:** after the pointer come only argument pushes and integer conversions. Then comes a
  `call` to a static PinvokeImpl method whose parameter at that position is a native pointer.
- **The method:** it has no exception clauses, and no branches or handler entries between the pin
  and the call.
- **Everything else** keeps its ordinary meaning, so storing the managed location into the
  native-typed local stays a located -2. That covers an escaping pointer, a managed callee, a
  second use, and a pin of `ldloca` or `ldflda`.

The call becomes `CallPinnedScalarNative` (record 740). Its operand stays the thunk's function
index. Its extra slot is a bit mask of the pinned argument positions: a stub may pin several, and
`Kernel32.GetProcessTimes` pins four. Each later pin of the same stub joins the already rewritten
call. `ScopedScalarPinWasm` lends the
callee a shadow-stack block (decision 0065) per pinned argument. Each lend has its own scratch
locals. The blocks are published back and released in reverse order after the host call returns,
before the result is stored and before any managed IL resumes:

- **Vector owner:** the suffix `[index, Length)` is lent. On the CLR the array can't move while it
  is pinned, so the callee may reach any later element from the element's address. The suffix is
  an exact superset, and untouched elements are copied back unchanged.
- **Projected field:** exactly that field's value is lent. It's read and written through the
  projection helpers, so a struct or class field updates in place, and neighbouring fields are
  never touched.
- **Null location** (`Unsafe.NullRef<T>()`): the callee gets the null address and nothing is
  lent, as the CLR pins a null byref to a null pointer.

## Why it is exact

- **The lend matches the thunk call.** It's lent only for one synchronous host call. Managed code
  between the pin and the call sees the owner as the CLR does. LibraryImport callees can't keep
  the pointer past their return.
- **An exception exit is clean.** A thunk that raises `DllNotFoundException` or
  `EntryPointNotFoundException` writes nothing. The block is released by the frame's decision
  0065 cleanup, and the owner is unchanged, as on the CLR.
- **A projected field is exact for this shape.** Its stub declares the native parameter as a
  pointer to one `T` (`ref T` marshals as `T*`). A callee that writes past the field would corrupt
  an unrelated variable on the CLR too.
- **An oversized suffix traps.** A suffix larger than the shadow stack is the decision 0065 trap,
  which stands in for the CLR's stack overflow. This is the same bound as decision 0145.

`UIntPtr&` isn't a managed location yet (`ManagedReferenceSignatures`), so `nuint& pinned` stays
-2. Pinned `bool&`, `byte&`, `char&` (lane B, #502), enum and struct byrefs, and pins of
`ldloca`/`ldflda` sources are separate shapes.

## Amendment: blittable struct cells (lane C2, #329, Stage 660)

LibraryImport stubs and CsWin32's friendly overloads pin `ref`, `in` and `out` struct parameters the
same way: `fixed (MSG* p = &msg) return __PInvoke(p, ...)` (`Interop.User32.GetMessageW`,
`PInvokeCore.GetClientRect`, `PInvoke.GetCursorPos`). The locals signature holds `valuetype T& pinned`
for a blittable `T` (decision 0073's native layout). It was already typed as a native pointer, so
storing a managed value cell into it was a located -2. The WinForms discovery list (#232) shows 24
such stops in C2's sites alone.

**Rule.** The pin is lowered by the thunk-mode match above, unchanged, with three differences:

- **The location:** the pinned local is stored from a value cell (`ValueLocation(T)`), and `T` has a
  native aggregate plan (Stage 145). Otherwise the store keeps its -2.
- **One value pin per call:** it never joins a call that another pin already rewrote. A second pin of
  the same call keeps its -2.
- **The call becomes `CallPinnedValueNative`** (record 780, lane C2's block 780-799). Its extra slot
  holds the pinned position (bits 0-4) and the plan (bits 5 and up).

`ScopedValuePinWasm.Lend` reads the cell's snapshot, through `ValueFieldProjections` for a projected
field. It stores the snapshot into a shadow-stack block of `sizeof(T)` bytes with `NativeAggregates`.
After the host call returns, `Publish` loads the block back into a new snapshot and writes it to the
cell. That happens before the thunk's result is stored and before any managed IL resumes, even when
the result reports failure. A null cell passes the null address and lends nothing.

**Why exactly one `T` is exact.** A `ref T` parameter names one variable of type `T` (ECMA-334,
reference parameters). C# defines pointer access only inside the variable that a `fixed` statement pins, so the
stub's `T*` reaches exactly `sizeof(T)` bytes. Unlike the scalar case, a value cell records no
owner and index (decision 0067 stores a cell per element), so a suffix can't be lent. The stub could
not rely on one either: it receives one variable, not an array. CsWin32 gives array parameters
`Span<T>` overloads, as in `MapWindowPoints(HWND, HWND, Span<POINT>)`, never `ref T`. Exception exits,
managed writes between the pin and the call, and the shadow-stack bound behave as for scalars.

**CsWin32's `SetLastError = true` wrapper.** CsWin32 routes such a function through a managed wrapper
around a local extern function, and the friendly overload's pin calls that wrapper, not the P/Invoke:

```csharp
Marshal.SetLastSystemError(0);
BOOL __retVal = LocalExternFunction(hWnd, lpRect);
Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
return __retVal;
```

Thunk mode accepts this wrapper as the call (`ScopedValuePins.ForwardingLeaf`, which Stage 295's
`AdjustWindowRectEx` match already used). Its body must be exactly this sequence. It must pass every
argument once, in order, to a static PreserveSig PinvokeImpl method of the same declaring type and
signature. The wrapper touches only the thread's last-error state, so a lend around the wrapper's
call is a lend around exactly the leaf's host call. This applies to all three pin kinds (character,
scalar and struct).

Still -2:

- the pointer kept on the evaluation stack across other statements. Roslyn does this when the pointer
  is the call's first argument and statements come between the pin and the call;
- pins of `ldloca`/`ldflda` sources.

**Closed generic pins (Stage 661).** A `!!N& pinned` local of a closed generic method takes the kind of
its primitive argument. `char` is the decision 0145 character pin, so the decision 0112 read-only span
pin applies (`Number.TryStringToNumber`). `int`, `uint`, `long`, `ulong` and `nint` are the scalar pin
above (`SystemParametersInfo<T>`). Any other argument, including `byte` and value types, keeps the
method-level -2.

## Amendment: a lend across a managed callee (lane C2, #329, Stage 667)

The coordinator approved this. CsWin32's `PInvokeCore.SendMessage<THwnd, TLParam>` pins its
`ref TLParam` and passes the address, as an `LPARAM`, to a managed overload. That overload runs managed
code (`IHandle.Handle`, then window procedures inside the native `SendMessage`) before it returns. A
copy lent across that call is exact only if no managed code inside it can reach the original location.

**The rule** has a stub side and a call-site side.
- **The stub side:** the stub has exactly the shape `ldarg p; stloc P(pinned); ldloc P; conv.u;
  stloc Q; <argument pushes>; ldloc Q; call f(void*); call M`, with no branches or handlers
  (`ManagedValueLends`). Its pointer load becomes `LendValueBegin` (record 781). That copies the
  value cell into a shadow-stack block of `sizeof(TLParam)` and pushes the block's address. M's call
  publishes the block back into the cell after it returns.
- **The call-site side:** every call to such a stub must pass `ldloca L` of a value-type local L of the
  calling frame. L's address may be taken nowhere else, except by `initobj`, a field read or a
  one-value field store. No branch target may lie between the argument and the call, and the call
  must be in no protected region. Every other call site is a located -2 at the call.

**Why it is exact.**
- **No other path to L:** only the calling frame can name L, and it is suspended in the call. No
  other address of L exists, so managed code inside the call (window procedures included) can reach
  it only through the LPARAM, which points at the copy.
- **Writes come back:** writes through the LPARAM are published to L when M returns, before the
  caller resumes.
- **Throws are safe:** a throw leaves L unpublished, but L belongs to a frame that no handler of its
  own can observe, so the CLR's partly written L is never read.

## Evidence

Stage 570 is an ordinary net10.0 library with `[LibraryImport]` declarations of the x86 kernel32
exports `InterlockedExchangeAdd(int*, int)`, `InterlockedCompareExchange64(long*, long, long)` and
`InterlockedExchange(nint*, nint)`. The source generator emits CoreLib's stub shape. Each callee
reads and writes through its pointer. The kernels cover:

- locals, array elements (including the last one), class and struct fields, and `uint`;
- repeated calls through one cell;
- several pins of one call: `GetProcessTimes` with four `out long`, and `GetProcessWorkingSetSize`
  with two `out nint`, one into a class field. They return only relations, such as a written exit
  time of 0 or a maximum above the minimum, so the CLR's real values and the host's fixed ones
  agree;
- 64-bit locals, array elements and fields, exchanged and unchanged;
- `nint` locals and fields;
- an escaping pointer, which stays -2.

The x86 CLR runs them against the real kernel32. Node and Edge run them with host entries over
memory 0, and all 16 results match.

## Addendum: joined struct pins and optional pointers (lane D, #329, Stage 807)

The struct amendment lent one pinned struct per P/Invoke call, on a straight path from the pin to the
call. CsWin32's uxtheme overloads need two more shapes, both on the WinForms startup path (#232):

- **Several struct pins on one call.** `PInvoke.GetThemeBackgroundContentRect(…, in RECT, out RECT)`
  pins both rectangles.
  - The first pin rewrites the call to `CallPinnedValueNative` as before.
  - A later pin of the same call, at another argument, becomes a `JoinPinnedValue` record (785) in
    place of its `conv.u`. Its operand is the call's record index, and its extra holds
    `position | plan << 5`.
  - **Typing:** `StackDepths` types each joined argument as `Native` at the call.
  - **Sizing:** `MethodCompiler` sizes the shadow stack for every joined struct.
  - **Emission:** `BranchWasm` lends every joined struct first, each with its own three scratch
    locals after the scalar lends' locals. Then it lends the call's own pin, makes the host call,
    publishes the call's own pin, and publishes the joined copies in reverse order. Each lend is a
    shadow-stack block released last-in, first-out.
- **An optional pointer argument.** `PInvoke.DrawThemeBackground(…, in RECT, RECT? clip)` passes
  `clip.HasValue ? &clipValue : null` between the pinned pointer's load and the call.
  - The thunk-mode argument walk accepts exactly one such ternary as one push: a `Conditional` whose
    first arm is simple pushes then a `Branch` to the join, and whose second arm (the conditional's
    target, right after that branch) is simple pushes up to the join. Each arm pushes one value.
    Simple pushes are loads, constants, null, frame addresses and integer conversions.
  - That ternary's conditional, branch and two targets are exempt from the no-branch rule between
    the pin and the call. Any other branch still keeps the located -2.

The lend is still exact. The copies are made at the call and published before managed IL resumes.
Code between the pin and the call can't write through an `in` location, and only the native callee
writes the copies.

## Addendum: scalar managed lends (lane D, #329, Stage 808)

The managed-lend amendment (Stage 667) lends a pinned struct `TLParam` across
`SendMessage<THwnd, TLParam>`'s managed callee. WinForms also instantiates that stub with scalars:
`SendMessage<TextBoxBase, int>`, `SendMessage<RichTextBox, int>`, and the `Point` and `Int32` forms.
Their pinned local is a scalar cell (`PinnedLocals.Scalar`).

- **The stub.** A stub of the same shape whose pinned local is an `Int32`, `Int64` or native int cell
  lowers its pointer load to `LendScalarBegin` (786) in place of `LendValueBegin`.
  - It takes a shadow-stack copy through decision 0186's scalar lend (`ScopedScalarPinWasm.Prepare`),
    in the first scoped-pin scratch locals.
  - The managed call two records later publishes the copy (`Finish`) when it returns, as for a
    struct.
- **Call sites.** The rule is unchanged: every call to a lending stub passes `ldloca L` of an exclusive
  frame local, outside any protected region, and that local may now be a scalar `int`, `long` or
  native int as well as a struct. A field argument, or a local whose address is taken elsewhere, keeps
  the located -2.
