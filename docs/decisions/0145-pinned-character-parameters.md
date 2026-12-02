# 0145 · Pinned `ref char` parameters passed to P/Invokes

Status: proposed in #329 (Claude, lane A). The coordinator chose the design. It was posted on #273
for lane B's managed-span pins (#383, decision 0111).

## Problem

The unchanged WinForms app stopped at `Interop.Kernel32.GetEnvironmentVariable` IL 0x1 (CoreLib
MethodDef 230). The generated LibraryImport stub does this:

```csharp
static uint GetEnvironmentVariable(string lpName, ref char lpBuffer, uint nSize)
{
    fixed (char* buffer = &lpBuffer)
    fixed (char* name = &Utf16StringMarshaller.GetPinnableReference(lpName))
    {
        Marshal.SetLastSystemError(0);
        uint result = __PInvoke(name, buffer, nSize);
        Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
        return result;
    }
}
```

`Environment.GetEnvironmentVariable` passes `ref MemoryMarshal.GetReference(span)` over a
`ValueStringBuilder`. That builder starts with a `stackalloc` buffer, which is native memory, and
grows into an `ArrayPool` `char[]`, which has a managed owner. The callee can't tell which one it
was given. A `ref char` here is a character location `(owner, index)`: a null owner means a
linear-memory byte address, and otherwise it's a `Chars` array and an element index. Pinning a
managed owner was -2.

`ScopedCharacterPins` already lends a pinned `ref char` to one native call
(`CallDynamicNative`). A native-backed location passes its own address. A managed owner gets a
shadow-stack copy (decision 0065) of the array suffix from the index, which is written back
before managed IL resumes. It only accepted that one call shape, immediately after the pointer.

## Rule

`ScopedCharacterPins` also accepts an ordinary **P/Invoke thunk call** as the pointer's
consumer, and only that:

- **The pin:**
  - The pinned local is stored once from a `ref char` parameter (`ldarg; stloc`).
  - It is read once, as `ldloc; conv.u`, optionally stored to one native-pointer local that is
    read once.
  - It is cleared only by the `ldc.i4.0; conv.u; stloc` unpin, after the call.
- **The call:**
  - After the pointer comes a straight run of argument pushes (loads, constants, integer
    conversions).
  - Then comes a `call` to a static PinvokeImpl method. Its parameter at the pointer's position
    is a native pointer.
- **The method:** it has no exception clauses, and no branches or handler entries between the
  pin and the call (the existing check).
- **Everything else** stays a located -2 at the pinned-local store: an escaping pointer, a managed
  callee, or a second use.

The call becomes `CallPinnedCharacterNative` in thunk mode: the extra slot holds the argument
position + 1, and the operand stays the thunk's function index. So it needs no new record id.
The emitter (`ScopedCharacterPinWasm.Prepare` / `Finish`) works like this:

- **Native-backed (or null) location:** the thunk receives the location's byte address. The
  native callee writes the caller's `stackalloc` buffer in place.
- **Managed owner:** the array suffix `[index, Length)` is copied to a 16-byte-aligned
  shadow-stack block, and the thunk receives the block. After it returns, the block is copied
  back and released.
  - The block is the whole suffix, an exact superset of the window the callee may write
    (`nSize ≤ the span length ≤ the suffix`).
  - Untouched elements are copied back unchanged.

## Why it is exact

- The copy is lent only for the duration of one synchronous host call. Managed code between the
  pin and the call reads the array as the CLR does. The write-back happens before any managed IL
  resumes, and the P/Invoke cannot keep the pointer past its return, because LibraryImport
  callees are synchronous.
- A thunk that raises `DllNotFoundException` or `EntryPointNotFoundException` before the host
  call writes nothing. The block is released by the frame's decision 0065 cleanup on the
  exception exit, and the array is unchanged, as on the CLR.
- Exhausting the shadow stack is the decision 0065 trap, which is the CLR's stack overflow.

## Also in this change

`MemoryMarshal.GetArrayDataReference<T>(T[])` lowers for `char[]` too, to a character location
(owner, 0). CoreLib's IL for it calls itself, because the JIT expands the intrinsic. The unlowered
call compiled to an endless `return_call`, the same failure as `Interlocked.ExchangeAdd` in #446.
Self-calling CoreLib intrinsics still need a general diagnostic. That is a follow-up.

## Evidence

Stage 436 is an ordinary net10.0 library that calls its own pinned-`ref char` P/Invoke to
`kernel32!GetEnvironmentVariableW` the way the CoreLib stub does. It covers:
- a `stackalloc` buffer via `MemoryMarshal.GetReference`, read and missing;
- `char[]` buffers via `GetArrayDataReference`, a long value and a too-small buffer;
- an escaping pointer, which stays -2.

The x86 CLR runs it with an oracle-set environment. Node and Edge run it with a host
`GetEnvironmentVariableW` over the same environment, and match. The WinForms entry moves past
`GetEnvironmentVariable` to `System.Number.ParseBinaryInteger<TChar, TInteger>` IL 0x3.
