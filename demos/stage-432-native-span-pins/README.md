# Stage 432 · Pinning native spans

Run `npm run demo -- stage-432-native-span-pins` on Windows with the .NET 10 SDK, the x86 runtime,
Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll`
natively and set `STANDARDWASM_COMPILER_PATH`.

CoreLib's `Interop.Kernel32.GetMessage`, on the WinForms startup path, formats Win32 error text
into a `stackalloc` buffer:

```csharp
Span<char> stackBuffer = stackalloc char[256];
fixed (char* bufferPtr = stackBuffer) { length = FormatMessage(..., bufferPtr, stackBuffer.Length, ...); }
```

When FormatMessage allocates the buffer itself, the method reads it through
`new ReadOnlySpan<char>((char*)nativeMsgPtr, length)`. Neither shape compiled: `ldloca` of the span
for `GetPinnableReference` was a located -2, and the native view constructor was only recognized for
`Span<char>`.

A `Span<char>(void*, int)` is already a native view: a null owner and a linear-memory byte address.
When every assignment of the span local is such a view, or the default (empty) span, its pinnable
reference is that address, or null for an empty span, as `GetPinnableReference` returns. The
pinned `char&` local then becomes a plain native-int local. Nothing is copied, and nothing moves while
pinned (`NativeSpanPins`). Every `ldloca` of the span must reach `initobj`, the native constructor, or
an ordinary instance call. So no array can be assigned to it in place.
`ReadOnlySpan<char>(void*, int)` now builds the same view with the read-only type.

The fixture is an ordinary .NET 10 library. The x86 CLR runs it as the oracle, and Node and Edge
must return its value for every kernel:

- the GetMessage shape: a stackalloc span pinned, written through the pointer, then sliced and read
- a `ReadOnlySpan<char>` view over native memory
- a pinned empty span, whose pointer is null

`ArrayBackedPin`, `MixedPin` and `MixedArrayPin` were diagnosed (-2) here until Stage 830 added the copy-pin with write-back for a writable `Span<char>`. They now compare with the CLR:
- an array-backed span's writes are copied back at the unpin;
- a native (stackalloc) span is pinned in place.