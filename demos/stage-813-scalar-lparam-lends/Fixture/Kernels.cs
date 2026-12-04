namespace ScalarLends
{
    public readonly struct LParam
    {
        public readonly nint Value;
        public LParam(nint value) => Value = value;
        public static unsafe implicit operator LParam(void* value) => new LParam((nint)value);
    }

    public interface IHandle { nint Handle { get; } }

    public sealed class TextBox : IHandle
    {
        public nint Handle => 9;
        public int Selection = 4;
    }

    // CsWin32's PInvokeCore.SendMessage<THwnd, TLParam>(…, ref TLParam lParam) with a scalar TLParam, as WinForms
    // instantiates SendMessage<TextBoxBase, int> and SendMessage<RichTextBox, int>: the stub pins `ref int` and passes its
    // address as an LPARAM to a managed overload, whose "window procedure" reads and writes through it.
    public static unsafe class Messages
    {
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

        // The "window procedure": EM_GETSEL-style reads and writes of the scalar behind LPARAM.
        private static nint WindowProcedure(nint handle, uint message, nint wParam, LParam lParam)
        {
            switch (message)
            {
                case 0x00B0: // an int: read, then write
                {
                    int* value = (int*)lParam.Value;
                    int seen = *value;
                    *value = seen * 3 + (int)wParam;
                    return seen + handle;
                }
                case 0x00B1: // a long
                {
                    long* value = (long*)lParam.Value;
                    *value = *value * 1000000007L + wParam;
                    return 1;
                }
                default: // a native int
                {
                    nint* value = (nint*)lParam.Value;
                    *value += handle * wParam;
                    return 2;
                }
            }
        }
    }

    public static class Kernels
    {
        public static int IntLParam()
        {
            var box = new TextBox();
            int selection = 11;
            nint result = Messages.SendMessage(box, 0x00B0, 5, ref selection);
            return (int)result * 1000 + selection;
        }

        public static int LongLParam()
        {
            var box = new TextBox();
            long value = 123456789L;
            nint result = Messages.SendMessage(box, 0x00B1, 7, ref value);
            return (int)result * 7 + (int)(value % 1000003);
        }

        public static int NativeIntLParam()
        {
            var box = new TextBox();
            nint value = 40;
            nint result = Messages.SendMessage(box, 0x00B2, 3, ref value);
            return (int)result * 100 + (int)value;
        }

        // Two lends in one method, one after the other.
        public static int TwoMessages()
        {
            var box = new TextBox();
            int first = 2, second = 8;
            Messages.SendMessage(box, 0x00B0, 1, ref first);
            Messages.SendMessage(box, 0x00B0, 2, ref second);
            return first * 100 + second;
        }

        // A field argument could be reached by managed code during the call: not an exclusive frame local.
        public static int RejectFieldArgument()
        {
            var box = new TextBox();
            Messages.SendMessage(box, 0x00B0, 1, ref box.Selection);
            return box.Selection;
        }

        // A second address use of the local could alias it during the call.
        public static unsafe int RejectSecondAddress()
        {
            var box = new TextBox();
            int selection = 6;
            int* alias = &selection;
            Messages.SendMessage(box, 0x00B0, 1, ref selection);
            return *alias;
        }
    }
}
