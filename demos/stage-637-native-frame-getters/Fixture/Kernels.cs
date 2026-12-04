using NativeFrameStructs;

namespace NativeFrameGetters
{
    public struct Extent
    {
        public int width, height;

        public int Width => width;
        public readonly int Height => height;
        public int Area => width * height; // not a plain field read
    }

    // Stage 637 (#329 lane C3b): a struct local whose address went to native code (`&local`, as WinForms passes
    // `&placement` to GetWindowPlacement and `&size` to GetTextExtentPoint32W), then read through a property getter
    // whose whole body is `ldarg.0; ldfld F; ret`. The pointer writers here are managed `unsafe` methods; the local
    // gets the same native frame slot either way.
    public static unsafe class Kernels
    {
        static void Fill(Placement* placement, uint show)
        {
            placement->length = sizeof(Placement);
            placement->flags = 5;
            placement->showCmd = show;
        }

        static void Measure(Extent* extent, int width, int height)
        {
            extent->width = width;
            extent->height = height;
        }

        // Form.UpdateWindowState's shape: GetWindowPlacement(hwnd, &wp); switch (wp.showCmd) ...
        public static uint OtherAssemblyGetter()
        {
            Placement placement = default;
            Fill(&placement, 3);
            return placement.ShowCmd;
        }

        public static int OwnGetters()
        {
            Extent extent = default;
            Measure(&extent, 7, 4);
            return extent.Width * 100 + extent.Height;
        }

        // Each getter call reads the slot's current bytes.
        public static int GetterAfterEachWrite()
        {
            Extent extent = default;
            int sum = 0;
            for (int i = 1; i <= 3; i++)
            {
                Measure(&extent, i * 10, i);
                sum += extent.Width + extent.Height;
            }
            return sum;
        }

        public static int GetterThenFieldWrite()
        {
            Extent extent = default;
            Measure(&extent, 2, 9);
            int before = extent.Width;
            extent.width = 6;
            return before * 10 + extent.Width;
        }

        // A getter that computes from several fields is not a plain field read. It was diagnosed (-2) until Stage 892
        // (decision 0237) passed the slot's own address as the receiver.
        public static int ComputedGetter()
        {
            Extent extent = default;
            Measure(&extent, 3, 5);
            return extent.Area;
        }
    }
}
