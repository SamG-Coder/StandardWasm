using System;
using WindowClassStructs;

namespace FunctionPointerFields
{
    // Stage 638 (#329 lane C3b): a function pointer field (ELEMENT_TYPE_FNPTR) is one native word, as on the x86 CLR.
    // WinForms' NativeWindow.WindowClass.RegisterClass fills a WNDCLASSW local and passes &windowClass to
    // GetClassInfo and RegisterClass. The pointer writers here are managed `unsafe` methods; the local gets the same
    // native frame slot. WindowClass lives in another assembly, as WNDCLASSW does (System.Private.Windows.Core), so
    // its fields are MemberRefs whose signatures name the function pointer type. No function pointer is ever called.
    public sealed unsafe class Registration
    {
        private readonly IntPtr _defWindowProc;
        private readonly uint _style;

        public Registration(IntPtr defWindowProc, uint style)
        {
            _defWindowProc = defWindowProc;
            _style = style;
        }

        static int Inspect(WindowClass* windowClass) =>
            (int)windowClass->style * 1000 + (int)(IntPtr)windowClass->lpfnWndProc + windowClass->cbClsExtra;

        static void Register(WindowClass* windowClass) => windowClass->cbClsExtra = 7;

        // RegisterClass's order: fields from this object, then &windowClass to native code, then more fields.
        public int Fill()
        {
            WindowClass windowClass = default;
            windowClass.style = _style;
            windowClass.lpfnWndProc = (delegate* unmanaged[Stdcall]<WindowHandle, uint, IntPtr, IntPtr, IntPtr>)_defWindowProc;
            Register(&windowClass);
            windowClass.hInstance = _defWindowProc;
            // NativeWindow.WindowClass reads lpfnWndProc back from the filled local (ldloc; ldfld).
            IntPtr procBack = (IntPtr)windowClass.lpfnWndProc;
            return Inspect(&windowClass) + (int)windowClass.hInstance + (int)procBack * 100;
        }
    }

    public static unsafe class Kernels
    {
        public static int NativeSlotWithFunctionPointer() => new Registration(new IntPtr(400), 3).Fill();

        public static int SizeOfWindowClass() => sizeof(WindowClass);

        public static int ManagedCopy()
        {
            WindowClass windowClass = default;
            windowClass.lpfnWndProc = (delegate* unmanaged[Stdcall]<WindowHandle, uint, IntPtr, IntPtr, IntPtr>)(void*)(IntPtr)42;
            windowClass.cbClsExtra = 5;
            WindowClass copy = windowClass;
            return (int)(IntPtr)copy.lpfnWndProc * 10 + copy.cbClsExtra;
        }
    }
}
