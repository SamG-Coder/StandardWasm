# Stage 475 · Native allocators

Run `npm run demo -- stage-475-native-allocators` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Decision 0138: the allocator P/Invokes that WinForms reaches are served by the module's own
NativeMemory heap (decision 0104), not by a host import. In the Stage 117 census, `ucrtbase!malloc`
and `free` alone have about 17,600 reverse dependents. The module uses that memory through raw
pointers, so it must come from memory 0's heap, which a JS host can't allocate from.

The fixture is an ordinary net10.0 library. It declares the same P/Invokes CoreLib uses and also
reaches them through `Marshal` and `NativeMemory`. No case returns a raw address:

- **MallocZero:** `malloc(0)` returns a unique non-null block.
- **MallocWriteRead:** a block written and read through a pointer.
- **CallocZeroed:** `calloc` zeroes even a block reused after dirty writes, and `calloc(0, n)` is
  non-null.
- **FreeNull:** `free`, `_aligned_free`, `CoTaskMemFree`, `SysFreeString` and `LocalFree` accept
  NULL, and `LocalFree` returns NULL.
- **AlignedMalloc:** `_aligned_malloc` honours alignments from 8 to 4096.
- **CoTaskMem:** `CoTaskMemAlloc(0)` is non-null.
- **LocalMemory:** `LocalAlloc` with `LMEM_FIXED` and with `LPTR` (zeroed); `LocalFree` returns
  NULL.
- **BstrLayout:** `SysAllocStringLen` writes a 4-byte byte-length prefix, the characters and a NUL
  terminator, for a copied string, an empty one and an uninitialized one.
- **MarshalHGlobal, MarshalCoTaskMem:** CoreLib's wrappers over the same entries.
- **SharedHeap:** a `malloc` block grows with `NativeMemory.Realloc` and is released with
  `NativeMemory.Free`, and the reverse, because both are one heap on Windows too.

All of these match the x86 CLR in Edge. `MarshalBstr` (`Marshal.StringToBSTR`) gets past its
allocation, but its closure reaches string comparison and stops at a located -2 in
`Ordinal.EqualsIgnoreCase_Scalar` (IL 0x0E), at `Unsafe.AddByteOffset` on a char reference. The oracle
records that location, which moves deeper as earlier stops in the closure are cleared (#603).

Not modelled, so located or trapped rather than approximated:
- Heap exhaustion traps, where Windows returns NULL and CoreLib throws `OutOfMemoryException`
  (decision 0104).
- `_aligned_malloc` with a non-power-of-two alignment traps, which matches ucrt's invalid-parameter
  fast-fail terminating the process.
- `LocalAlloc` flags other than `LMEM_FIXED` and `LPTR` ask for moveable handles. A constant flags
  argument is a located -2 at the call: `MoveableFlags` records it for `LMEM_MOVEABLE`. Only
  non-constant flags reach the run-time trap.
- The `Global*` family, `realloc`, `CoTaskMemRealloc` and `LocalReAlloc` keep the ordinary native
  thunk, and the WinForms reference reaches none of the reallocation entries.
