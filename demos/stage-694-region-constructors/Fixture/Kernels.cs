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

        public void Dispose() => Region = default;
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
    }
}
