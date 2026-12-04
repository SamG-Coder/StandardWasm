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
- `CopiedCulturePin` (#232, `CultureInfo.GetUserDefaultUICulture`'s shape): a span that holds either a stackalloc
  view or an array's, through a copied temporary. A span with at least one proven native store, whose copy-pin proof
  (below) does not hold, pins with a run-time owner check, as a `Span<char>` parameter does. A native view pins at its
  address. A nonempty array-backed one traps, because native code can't write into it and the CLR would keep those
  writes. This case takes the stackalloc branch here and matches the CLR.
- `ArrayBackedPin`, `MixedPin` and `MixedArrayPin`: since Stage 850, a writable `Span<char>` local whose pin passes the
  copy-pin proof (alias-free live range) lowers as a copy-pin with write-back, and the run-time check doesn't take it.
  A native (stackalloc) view is pinned in place, and an array-backed span's writes are copied back at the unpin.
  `MixedArrayPin` takes the array branch, so the run-time check would have trapped on it. All three compare with the CLR.
