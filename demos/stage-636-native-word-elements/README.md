# Stage 636 · Native-word array elements

Run `npm run demo -- stage-636-native-word-elements` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

## The problem

The WinForms discovery build (#232) trapped `ScreenDcCache::Acquire` at IL 0x0B and `ScreenDcCache::Release` at IL 0x1D. WinForms keeps cached screen DCs in a static `IntPtr[]` and moves them in and out with `Interlocked.Exchange(ref s_items[i], IntPtr.Zero)` and `Interlocked.CompareExchange(ref s_items[i], value, IntPtr.Zero)`.

`ldelema IntPtr` had no managed location. The compiler already gave element addresses to `int`, `uint`, `long`, `ulong`, `byte`, `bool`, `char` and `ushort` arrays, and to value-type arrays, but not to native-word arrays.

## What changed

An `IntPtr[]` or `UIntPtr[]` element address is now a `NativeIntLocation` on the array's native-word vector, the same location a native int local's cell uses:
- **Accesses:** it admits `ldind.i` and `stind.i`.
- **Callees:** it passes to `ref IntPtr` and `ref UIntPtr` parameters, Interlocked's included. A `ref UIntPtr` parameter now shares the native-word location, as `ref uint` shares `ref int`'s; before, it was refused.
- **Interlocked:** CoreLib's `Interlocked.CompareExchange(ref IntPtr, IntPtr, IntPtr)` reinterprets its location through `Unsafe.As<nint, int>`, whose body falls back to throwing. It now gets the same exact native-word body as `Exchange(ref IntPtr, IntPtr)` (`NativeExchangeWasm`): store only when the current value equals the comparand, and return the previous value.
- **Range and null checks:** the address is taken as for the other primitive arrays (`ManagedLocationWasm.TakeElement`). An out-of-range index throws `IndexOutOfRangeException` and a null array throws `NullReferenceException`, both at the `ldelema`, as on the CLR.

`short[]` and `sbyte[]` element addresses are unchanged. They need sign-extending loads through a shared vector, so they stay diagnosed.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **ScreenDcCache's loops:** the exact Acquire and Release loops, taking and returning two entries.
- **A full cache:** five releases into four slots; the fifth finds no free slot.
- **Element references:** a `ref IntPtr` local and a `ref IntPtr` argument into `IntPtr[]` elements, and `ref UIntPtr` stores of `UIntPtr.MaxValue` and `UIntPtr.Zero`.
- **Failures:** an out-of-range index and a null array, caught as the CLR's exceptions.
