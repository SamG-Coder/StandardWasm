using System;

namespace RegionConstructors
{
    public struct GpRegion { }

    public struct RectF
    {
        public float X, Y, Width, Height;
    }

    // CsWin32's HRGN shape.
    public readonly struct RegionHandle
    {
        public readonly IntPtr Value;
        public RegionHandle(IntPtr value) { Value = value; }
        public bool IsNull => Value == IntPtr.Zero;
    }

    // CsWin32's RegionScope shape: a ref struct whose constructors assign their own property.
    public ref struct RegionScope
    {
        public RegionHandle Region { get; private set; }

        public RegionScope(IntPtr handle)
        {
            Region = default;
            if (handle != IntPtr.Zero) Region = new RegionHandle(handle);
        }

        public RegionScope(int left, int right)
        {
            Region = new RegionHandle((IntPtr)(left * 100 + right));
        }

        // CsWin32's RegionScope(Rectangle): the setter's argument calls getters on the address of a struct parameter.
        public RegionScope(Box rectangle)
        {
            Region = Native.CreateRectRgn(rectangle.X, rectangle.Y, rectangle.Right, rectangle.Bottom);
        }

        // CsWin32's RegionScope(Region, HWND): a local handle, an early return, and `Region = default` through an
        // initobj temporary.
        public RegionScope(int window, bool simple)
        {
            RegionHandle region = Native.CreateRectRgn(0, 0, 0, window);
            if (Native.GetWindowRgn(simple, region) == 1)
            {
                Region = region;
                return;
            }
            Native.DeleteObject(region);
            Region = default;
        }

        public void Dispose() => Region = default;
    }

    public struct Box
    {
        private int x, y, width, height;
        public Box(int x, int y, int width, int height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public int X => x;
        public int Y => y;
        public int Right => x + width;
        public int Bottom => y + height;
    }

    public static class Native
    {
        public static RegionHandle CreateRectRgn(int left, int top, int right, int bottom) =>
            new RegionHandle((IntPtr)(left * 1000 + top * 100 + right * 10 + bottom));
        public static int GetWindowRgn(bool simple, RegionHandle region) => simple ? 1 : 0;
        public static int DeleteObject(RegionHandle region) => 1;
    }

    // A finalizable class: allocating one makes the module track finalizers, so managed cells carry their owner
    // (decision 0106) while a constructor that cannot collect still publishes no frame roots.
    public sealed class Finalizable
    {
        public int Value = 5;
        ~Finalizable() { }
    }

    // Stage 694 (#329 lane C3b): two roots on WinForms' region path.
    // - System.Drawing's Region constructor clears a pointer local with `initobj` and passes its address to GDI+
    //   (`GpRegion* region = default; GdipCreateRegionRect(&rect, &region)`).
    // - CsWin32's RegionScope constructor assigns its own property: a value constructor lending `this` to its setter.
    public static unsafe class Kernels
    {
        static int CreateRegionRect(RectF* rect, GpRegion** region)
        {
            *region = (GpRegion*)(nint)((int)rect->Width + 40);
            return 0;
        }

        static int CheckStatus(int status) => status;

        public static int PointerLocalDefault()
        {
            GpRegion* region = default;
            RectF rect = default;
            rect.Width = 2;
            CheckStatus(CreateRegionRect(&rect, &region));
            return (int)(nint)region;
        }

        public static int ConstructorSetsOwnProperty()
        {
            var scope = new RegionScope((IntPtr)7);
            int set = (int)scope.Region.Value;
            var empty = new RegionScope(IntPtr.Zero);
            return set * 10 + (empty.Region.IsNull ? 1 : 0);
        }

        public static int ConstructorSetterWithArguments()
        {
            var scope = new RegionScope(3, 4);
            int before = (int)scope.Region.Value;
            scope.Dispose();
            return before * 10 + (scope.Region.IsNull ? 1 : 0);
        }

        // The WinForms module tracks finalizers: the lent cell must use the module's cell layout.
        public static int ConstructorSetterWithFinalizers()
        {
            var tracked = new Finalizable();
            GC.SuppressFinalize(tracked);
            var scope = new RegionScope((IntPtr)6);
            return (int)scope.Region.Value * 10 + tracked.Value;
        }

        public static int RejectSetterArgumentGetters()
        {
            var tracked = new Finalizable();
            GC.SuppressFinalize(tracked);
            var box = new RegionScope(new Box(1, 2, 3, 4));
            return (int)box.Region.Value * 10 + tracked.Value;
        }

        public static int SetterLocalAndDefault()
        {
            var tracked = new Finalizable();
            GC.SuppressFinalize(tracked);
            var simple = new RegionScope(7, true);
            var complex = new RegionScope(7, false);
            return ((int)simple.Region.Value * 10 + (complex.Region.IsNull ? 1 : 0)) * 10 + tracked.Value;
        }
    }
}
