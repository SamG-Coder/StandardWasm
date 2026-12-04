# Stage 694 · Region constructors

To run it, use `npm run demo -- stage-694-region-constructors` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

G4's startup trace (#232) runs two region methods with roots of their own.

**`System.Drawing.Region(RectangleF)`** @6 starts with:

```
ldloca.0; initobj GpRegion*          // GpRegion* region = default;
...; ldloca.0; conv.u; call GdipCreateRegionRect
```

The local's address goes to native code, so it lives in a native frame word. The frame binder accepted `ldloca; initobj` only for struct slots, so clearing a word slot was -2.

**CsWin32's `RegionScope`** constructor assigns its own property (`Region = default; … Region = new HRGN(…)`). That passes the constructor's `this` to its setter, which writes it:
- Decision 0075 keeps a value constructor's `this` inside its frame.
- Decision 0049's snapshot receiver lets only read-only methods take it.

The setter was compiled read-only and its store was -2 (`RegionScope.set_Region` @0).

## What changed

- **Pointer words:** `ldloca p; initobj T` on a native-word slot is now `ldc.i4.0; conv.u; stloc p`, exactly `p = default` (`NativeFrameWasm.BindAddresses`).
- **Constructor setters:** a value constructor's `ldarg.0` consumed by a direct call to its own property setter is lent to that call (`BorrowConstructorThis`, the same scheme as Stage 690's field lend).
  - The call gets a cell holding the constructor's current value. When it returns, the cell's value becomes the constructor's value.
  - Nothing else can reach `this` during the call: decision 0075 keeps every other address of it inside the frame.
  - A call inside a protected region stays diagnosed.
  - Other calls on `this` keep decision 0049's snapshot receiver.
- **Argument shapes:** the borrow's straight-line scan (`NativeFrameWasm.BorrowingCall`) now also passes:
  - a `ldloca t; initobj T` pair, a construction over temporary operands, and arithmetic on two temporaries, such as `default`, `new HRGN(v)` and `left * 100 + right` as arguments;
  - for constructor lends, a call over temporaries only, such as `rect.X` on `ldarga`.

  None of these can reach the lent address.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **`Region`'s shape:** a pointer local cleared with `initobj`, then written by native code through `&region`.
- **`RegionScope`'s constructors:** one sets its property to `default` and then conditionally to `new RegionHandle(h)`; another passes a computed handle.
- **Dispose:** a Dispose that resets the property afterwards.
- **A module that tracks finalizers:** `ConstructorSetterWithFinalizers` and `SetterLocalAndDefault` allocate a finalizable object and call `GC.SuppressFinalize`.
  - The module then gives every managed cell an owner slot (decision 0106), while a constructor that can't collect still publishes no roots.
  - The lent cell must use the module's layout: before the fix, WinForms' `RegionScope::.ctor` failed validation (`struct.new` needs 2 arguments, got 1).
  - `SetterLocalAndDefault` is CsWin32's `RegionScope(Region, HWND)` shape: a local handle, an early return, and `Region = default` through an `initobj` temporary.
- **`SetterArgumentGetters`:** CsWin32's `RegionScope(Rectangle)` shape, `Region = CreateRectRgn(rect.X, rect.Y, rect.Right, rect.Bottom)`. The setter's argument calls getters on the address of a struct parameter (`ldarga`).
  - The lend's straight-line scan now passes a call whose receiver and arguments all lie above the lent address.
  - It still stops at any other use of the constructor's `this`.
