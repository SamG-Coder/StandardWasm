using System.Runtime.InteropServices;

namespace ManagedLends
{
    public struct Rect { public int Left, Top, Right, Bottom; }

    public readonly struct LParam
    {
        public readonly nint Value;
        public LParam(nint value) => Value = value;
        public static unsafe implicit operator LParam(void* value) => new LParam((nint)value);
    }

    public interface IHandle { nint Handle { get; } }

    public sealed class Window : IHandle
    {
        public nint Handle => 7;
        public Rect Bounds = new Rect { Left = 1, Top = 2, Right = 3, Bottom = 4 };
    }

    // CsWin32's PInvokeCore.SendMessage shapes. The generic overload pins `ref TLParam` and passes its address
    // as an LPARAM to a managed overload, which runs managed code (here the "window procedure") that writes through
    // the pointer, as WM_GETMINMAXINFO and WM_NCCALCSIZE handlers do.
    public static unsafe class Messages
    {
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        private static extern void* Copy(void* destination, void* source, nuint count);

        public static nint SendMessage<THwnd, TLParam>(THwnd hWnd, uint message, nint wParam, ref TLParam lParam)
            where THwnd : IHandle where TLParam : unmanaged
        {
            fixed (void* pointer = &lParam)
                return SendMessage(hWnd, message, wParam, (LParam)pointer);
        }

        public static nint SendMessage<THwnd>(THwnd hWnd, uint message, nint wParam, LParam lParam) where THwnd : IHandle
        {
            nint handle = hWnd.Handle;
            return WindowProcedure(handle, message, wParam, lParam);
        }

        // The "window procedure": managed code writing through LPARAM, then a native copy into it.
        private static nint WindowProcedure(nint handle, uint message, nint wParam, LParam lParam)
        {
            var rect = (Rect*)lParam.Value;
            if (message == 0x0024) // WM_GETMINMAXINFO-style: write fields through the pointer
            {
                rect->Right += (int)handle;
                rect->Bottom = rect->Top + (int)wParam;
                return 1;
            }
            var replacement = new Rect { Left = 10, Top = 20, Right = 30, Bottom = 40 };
            Copy(rect, &replacement, (nuint)sizeof(Rect));
            return 2;
        }
    }

    public static class Kernels
    {
        public static int WritesThroughLParam()
        {
            var window = new Window();
            Rect rect = new Rect { Left = 5, Top = 6, Right = 7, Bottom = 8 };
            nint result = Messages.SendMessage(window, 0x0024, 100, ref rect);
            return (int)result * 100000 + rect.Left * 10000 + rect.Top * 1000 + rect.Right * 10 + rect.Bottom;
        }

        public static int NativeCopyThroughLParam()
        {
            var window = new Window();
            Rect rect = default;
            nint result = Messages.SendMessage(window, 0x0083, 0, ref rect);
            return (int)result * 100000 + rect.Left + rect.Top * 10 + rect.Right * 100 + rect.Bottom * 1000;
        }

        // The window's field could be reached by managed code during the call: not an exclusive frame local.
        public static int RejectFieldArgument()
        {
            var window = new Window();
            Messages.SendMessage(window, 0x0024, 1, ref window.Bounds);
            return window.Bounds.Right;
        }

        // A second address use of the local could alias it during the call.
        public static unsafe int RejectSecondAddress()
        {
            var window = new Window();
            Rect rect = default;
            Rect* alias = &rect;
            Messages.SendMessage(window, 0x0024, 1, ref rect);
            return alias->Right;
        }
    }
}
