# 0138 · Native allocators on the module heap

Status: proposed in #329 (Claude, lane G). Lane A agreed to the design and to the exactness notes
below.

## Context

The WinForms reference reaches CoreLib's allocator P/Invokes:
- `ucrtbase` `malloc`, `calloc`, `free`, `_aligned_malloc` and `_aligned_free`
- `ole32` `CoTaskMemAlloc` and `CoTaskMemFree`
- `kernel32` `LocalAlloc` and `LocalFree`
- `oleaut32` `SysAllocStringLen` and `SysFreeString`

In the Stage 117 census, `malloc` and `free` alone have about 17,600 reverse dependents. Through
decision 0083 these would be host imports. The module then uses the memory through raw pointers in
memory 0, so it must come from the heap the module owns (decision 0104), which a JS host can't
allocate from.

## Decision

A P/Invoke whose DLL (`name` or `name.dll`, without case), exact entry name and exact signature
match one of these entries, and that doesn't request `SetLastError`, becomes a `HeapInvoke` thunk:
`ldarg …; NativeMemoryCall(operation, heap); ret`. It has no import and no presence check
(`NativeHeapImports`, `NativeThunks.HeapRecords`). Its blocks come from decision 0104's heap, so
`malloc` and `NativeMemory` blocks are interchangeable, as they are on Windows.

| Entry | Operation | Windows behaviour kept |
| --- | --- | --- |
| `malloc(nuint)`, `CoTaskMemAlloc(nuint)` | `Alloc` | a zero size returns a unique non-null block |
| `calloc(nuint, nuint)` | `AllocZeroedCount` | zeroed; a zero count is non-null |
| `free`, `_aligned_free`, `CoTaskMemFree` | `Free` / `AlignedFree` | NULL is a no-op |
| `_aligned_malloc(size, alignment)` | `AlignedAllocStrict` | alignment honoured |
| `LocalAlloc(flags, bytes)` | `LocalAllocFlags` | `LMEM_FIXED` and `LPTR` return a fixed pointer |
| `LocalFree(handle)` | `LocalFreeHandle` | returns NULL; NULL is a no-op |
| `SysAllocStringLen(source, length)` | `BstrAllocLength` | uint32 byte-length prefix, characters copied when `source` is non-null, NUL terminator; the BSTR points at the first character |
| `SysFreeString(bstr)` | `BstrFree` | NULL is a no-op; otherwise the block before the prefix is freed |

## CLR-to-Wasm differences

- **Exhaustion:** the heap traps, as in decision 0104, where Windows returns NULL and CoreLib
  throws `OutOfMemoryException`.
- **calloc overflow:** a `count * size` product above 32 bits traps (decision 0104's
  `AllocZeroedCount` guard), where Windows `calloc` returns NULL.
- **Bad alignment:** `_aligned_malloc` with a zero or non-power-of-two alignment traps. That
  matches Windows: ucrt's default invalid-parameter handler terminates the process (fast-fail), and
  a trap is this module's process termination. `NativeMemory.AlignedAlloc` keeps its
  `ArgumentException`.
- **Moveable handles:** `LocalAlloc` flags other than `LMEM_FIXED` (0) and `LPTR`/`LMEM_ZEROINIT`
  (0x40) ask for moveable handles, which are not modelled.
  - When a direct call passes the flags as a constant (CoreLib's call sites do), the call is a
    located -2 (`NativeHeapImports.CheckConstantLocalAllocFlags`).
  - Only flags that are not a visible constant reach the thunk's run-time trap.
  - Fixed memory is returned zeroed, which is one of the contents Windows allows.
- **Huge BSTRs:** `SysAllocStringLen` lengths whose byte size passes 32 bits trap where Windows
  returns NULL.
- **Not covered:** the `Global*` family (moveable handles), `realloc`, `_aligned_realloc`,
  `CoTaskMemRealloc` and `LocalReAlloc` keep the ordinary thunk. Their zero-size and handle
  semantics differ from `NativeMemory.Realloc`, and the WinForms reference reaches none of them
  except `Global*`.

## Verification

Stage 475 compares an ordinary library against the x86 CLR in Edge. The library calls these exact
P/Invokes, plus `Marshal.AllocHGlobal`/`AllocCoTaskMem`/`StringToBSTR` and `NativeMemory`.
