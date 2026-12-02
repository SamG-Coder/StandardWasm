# Stage 436 · Pinned `ref char` parameters passed to P/Invokes

Run `npm run demo -- stage-436-pinned-character-parameters` on Windows with the .NET 10 SDK, the
x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

CoreLib's `Interop.Kernel32.GetEnvironmentVariable` (on the WinForms startup path) pins its
`ref char lpBuffer` parameter and passes the pointer to the `GetEnvironmentVariableW` P/Invoke.
The buffer is a `stackalloc` span (native memory) or an `ArrayPool` `char[]` (a managed owner).
Decision 0145 lends the native callee the location for exactly that call:

- **Native-backed buffer:** the thunk gets its own address.
- **Managed array:** the thunk gets a shadow-stack copy of the array suffix, written back as soon
  as it returns.

Only a pointer that reaches one P/Invoke argument in straight-line code is accepted. Anything
else stays a located -2.

The fixture is an ordinary net10.0 library with its own
`[DllImport("kernel32")] GetEnvironmentVariableW(char*, char*, uint)`, called through the CoreLib
shape `fixed (char* p = &buffer)`. The x86 CLR runs it against the real kernel32, with an
environment set by the oracle. Node and Edge run it with a host `GetEnvironmentVariableW` over
the same environment. They must return the CLR's values for each kernel:

- `StackBuffer`: a `stackalloc` buffer via `MemoryMarshal.GetReference`
- `MissingVariable`: a variable that isn't set
- `ArrayBuffer`: a `char[]` buffer via `MemoryMarshal.GetArrayDataReference`, holding a long value.
  Its last element stays untouched.
- `SmallArrayBuffer`: a buffer that is too small. The callee returns the required size, and
  Windows writes a NUL at `buffer[0]`.

`RejectEscapingPointer` (the pinned pointer stored to a static) must be diagnosed (-2).
