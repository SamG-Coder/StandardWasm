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
