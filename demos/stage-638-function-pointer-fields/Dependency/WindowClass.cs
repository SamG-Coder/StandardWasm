using System;

namespace WindowClassStructs
{
    // CsWin32's HWND shape: a one-word handle struct.
    public struct WindowHandle
    {
        public IntPtr Value;
    }

    // WNDCLASSW's shape: a native struct with an unmanaged function pointer field (lpfnWndProc). Its signature names
    // WindowHandle, a TypeDef here and a TypeRef in every assembly that reads the field.
    public unsafe struct WindowClass
    {
        public uint style;
        public delegate* unmanaged[Stdcall]<WindowHandle, uint, IntPtr, IntPtr, IntPtr> lpfnWndProc;
        public int cbClsExtra;
        public char* lpszClassName;
        public IntPtr hInstance;
    }
}
