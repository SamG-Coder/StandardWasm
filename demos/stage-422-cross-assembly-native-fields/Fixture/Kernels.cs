using System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CrossAssemblyNativeFields
{
    // Stage 422 (#380): fields of blittable structs defined in another bundle assembly, read and written
    // through pointers (decision 0071's p->F) and stored into address-taken struct locals (#343).
    public static unsafe class Kernels
    {
        private static IntPtr procedure = (IntPtr)0x1234;
        private static int flag = 1;

        // A checksum over every WNDCLASSW field, read through the pointer.
        private static long Sum(WNDCLASSW* c)
        {
            long sum = c->style + (long)c->lpfnWndProc * 3 + c->cbClsExtra * 5 + c->cbWndExtra * 7 +
                (long)c->hInstance.Value * 11 + (long)c->hIcon * 13 + (long)c->hCursor * 17 + (long)c->hbrBackground.Value * 19;
            if (c->lpszMenuName.Value != null) sum += c->lpszMenuName.Value[0] * 23;
            if (c->lpszClassName.Value != null) sum += c->lpszClassName.Value[0] * 29 + c->lpszClassName.Value[1] * 31;
            return sum;
        }

        // WinForms' NativeWindow.WindowClass.RegisterClass: stores from calls, instance fields, a local,
        // a module lookup through implicit conversions and a pinned class name, then &windowClass.
        public static long RegisterClassShape() => new WindowClass().Register();

        private sealed class WindowClass
        {
            private uint classStyle = 0x20;
            private IntPtr windowProcedure = (IntPtr)0x77;
            private string className = "Form";

            internal long Register()
            {
                WNDCLASSW windowClass = default;
                windowClass.hbrBackground = (HBRUSH)PInvokeCore.GetStockObject(5);
                windowClass.style = classStyle;
                IntPtr pointer = windowProcedure;
                windowClass.lpfnWndProc = pointer;
                windowClass.hInstance = PInvokeCore.GetModuleHandle((char*)null);
                fixed (char* name = className)
                {
                    windowClass.lpszClassName = name;
                    return Sum(&windowClass);
                }
            }
        }

        // #380 as filed: the stored value is a static field load.
        public static long StaticFieldStore()
        {
            WNDCLASSW windowClass = default;
            windowClass.lpfnWndProc = procedure;
            windowClass.cbWndExtra = flag + 8;
            return Sum(&windowClass);
        }

        // Writes through the pointer, then reads the local back after its address escaped.
        public static long PointerWritesThenLocalReads()
        {
            WNDCLASSW windowClass = default;
            WNDCLASSW* pointer = &windowClass;
            pointer->style = 3;
            pointer->cbClsExtra = -4;
            pointer->hIcon = (IntPtr)9;
            return windowClass.style * 100 + windowClass.cbClsExtra * 10 + (long)windowClass.hIcon + Sum(pointer);
        }

        // A nested struct field of a struct from another assembly (MSG.pt), through the pointer.
        public static long NestedPointField()
        {
            MSG message = default;
            message.message = 0x0201;
            MSG* pointer = &message;
            pointer->pt.x = 15;
            pointer->pt.y = -6;
            pointer->pt = new POINT { x = pointer->pt.x + 1, y = pointer->pt.y * 2 };
            return message.message + message.pt.x * 1000 + message.pt.y;
        }

        // Stores both before and after the address escapes into a callee that writes the struct.
        public static long StoresAroundEscape()
        {
            WNDCLASSW windowClass = default;
            windowClass.cbClsExtra = 2;
            Fill(&windowClass);
            windowClass.cbWndExtra = windowClass.cbClsExtra + 1;
            return Sum(&windowClass);
        }

        private static void Fill(WNDCLASSW* c)
        {
            c->cbClsExtra *= 10;
            c->hCursor = (IntPtr)c->cbClsExtra;
        }

        // A stored value computed across branches. Diagnosed until Stage 892 (decision 0236) made the address the
        // slot's own, so the store is exact.
        public static long ConditionalStore()
        {
            WNDCLASSW windowClass = default;
            windowClass.cbWndExtra = flag == 1 ? 4 : 5;
            return Sum(&windowClass);
        }
    }
}
