using System;
using System.Runtime.InteropServices;
using CrossAssemblyTypes;

namespace CrossAssemblyPointeesFixture
{
    // Stage 535 (lane E of #329): P/Invokes whose parameters point to value types from another assembly. Guid comes from
    // CoreLib through the netstandard facade; Rect and Counter from the CrossAssemblyTypes library. The x86 CLR passes the
    // caller's address unchanged; the compiler now resolves each pointee through the bundle and measures its layout in the
    // defining assembly. The same cases run on the x86 CLR against the real DLLs and in Edge. Each case packs up to six fields
    // of -100..899 into one long (see Pack).
    public static unsafe class Cases
    {
        [DllImport("ole32.dll")] private static extern int CoCreateGuid(Guid* guid);
        [DllImport("user32.dll")] private static extern int AdjustWindowRectEx(Rect* rect, uint style, int menu, uint exStyle);
        [DllImport("kernel32.dll")] private static extern int QueryPerformanceCounter(Counter* counter);
        [DllImport("user32.dll", EntryPoint = "AdjustWindowRectEx")]
        private static extern int AdjustFrame(Frame* frame, uint style, int menu, uint exStyle);

        // A pointee defined beside the P/Invoke whose field is a value type from another assembly, as CsWin32's
        // WINDOWPLACEMENT (System.Windows.Forms.Primitives) holds POINT and RECT from System.Private.Windows.Core.
        public struct Frame
        {
            public Rect Bounds;
        }

        // A frame struct with a function-pointer field, as CsWin32's WNDCLASSW holds lpfnWndProc: a native layout
        // measures it as a four-byte table index on wasm32.
        public struct Hooked
        {
            public delegate*<int, int> Procedure; // the same function-pointer field element (0x1B)
            public Rect Bounds;
        }

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // CoCreateGuid into a Guid: S_OK, the version nibble and the RFC 4122 variant, read back through the Guid's bytes.
        public static long GuidPointer()
        {
            Guid guid;
            int hr = CoCreateGuid(&guid);
            byte* bytes = (byte*)&guid;
            return Pack(Pack(Pack(0, hr), bytes[7] >> 4), bytes[8] >> 6);
        }

        // AdjustWindowRectEx on a Rect from another assembly: a client rectangle grown by a popup's border, with and without
        // a caption, as the result and the four edges.
        public static long RectPointer()
        {
            Rect rect;
            rect.Left = 100; rect.Top = 100; rect.Right = 300; rect.Bottom = 200;
            int result = AdjustWindowRectEx(&rect, 0x80800000, 0, 0); // WS_POPUP | WS_BORDER
            long packed = Pack(Pack(0, result), rect.Left);
            packed = Pack(packed, rect.Top);
            packed = Pack(packed, rect.Right);
            return Pack(packed, rect.Bottom - 100);
        }

        // AdjustWindowRectEx through the local Frame: the same edges as RectPointer.
        public static long LocalPointeeWithForeignField()
        {
            Frame frame;
            frame.Bounds.Left = 100; frame.Bounds.Top = 100; frame.Bounds.Right = 300; frame.Bounds.Bottom = 200;
            int result = AdjustFrame(&frame, 0x80800000, 0, 0); // WS_POPUP | WS_BORDER
            long packed = Pack(Pack(0, result), frame.Bounds.Left);
            packed = Pack(packed, frame.Bounds.Top);
            packed = Pack(packed, frame.Bounds.Right);
            return Pack(packed, frame.Bounds.Bottom - 100);
        }

        // AdjustWindowRectEx on the Rect field of a frame struct that also holds a function pointer.
        public static long FunctionPointerFieldFrame()
        {
            Hooked hooked;
            hooked.Procedure = null;
            hooked.Bounds.Left = 100; hooked.Bounds.Top = 100; hooked.Bounds.Right = 300; hooked.Bounds.Bottom = 200;
            int result = AdjustWindowRectEx(&hooked.Bounds, 0x80800000, 0, 0);
            long packed = Pack(Pack(0, result), hooked.Bounds.Left);
            packed = Pack(packed, hooked.Bounds.Bottom - 100);
            return Pack(packed, hooked.Procedure == null ? 1 : 0);
        }

        // QueryPerformanceCounter into a one-field struct from another assembly: TRUE, and two readings that don't go back.
        public static long CounterPointer()
        {
            Counter first, second;
            int ok = QueryPerformanceCounter(&first) & QueryPerformanceCounter(&second);
            return Pack(Pack(0, ok), second.Value >= first.Value && first.Value > 0 ? 1 : 0);
        }
    }
}
