using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace UnmanagedVtableCalls
{
    // CsWin32's one-word HRESULT, as WinForms' COM vtables return it.
    public readonly struct HRESULT
    {
        public readonly int Value;
        public HRESULT(int value) => Value = value;
    }

    // An IStream-like COM object implemented in managed code, the way WinForms' COM-callable wrappers
    // are: a native object whose first word is its vtable, slots filled with [UnmanagedCallersOnly]
    // statics, and calls made through `delegate* unmanaged[Stdcall]` as CsWin32 emits them.
    public static unsafe class Kernels
    {
        private struct Object
        {
            public void** Vtable;
            public int Position;
            public int References;
        }

        private static readonly byte[] Data = { 3, 1, 4, 1, 5, 9, 2, 6 };

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static uint AddRef(Object* self) => (uint)++self->References;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static uint Release(Object* self) => (uint)--self->References;

        // ISequentialStream::Read(void* pv, uint cb, uint* pcbRead)
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static HRESULT Read(Object* self, void* buffer, uint count, uint* read)
        {
            uint copied = 0;
            while (copied < count && self->Position < Data.Length)
                ((byte*)buffer)[copied++] = Data[self->Position++];
            if (read != null) *read = copied;
            return new HRESULT(copied == count ? 0 : 1); // S_OK or S_FALSE
        }

        [UnmanagedCallersOnly]
        private static int Twice(int value) => value * 2;

        private static Object* Create()
        {
            void** vtable = (void**)NativeMemory.AllocZeroed((nuint)(4 * sizeof(void*)));
            vtable[1] = (delegate* unmanaged[Stdcall]<Object*, uint>)&AddRef;
            vtable[2] = (delegate* unmanaged[Stdcall]<Object*, uint>)&Release;
            vtable[3] = (delegate* unmanaged[Stdcall]<Object*, void*, uint, uint*, HRESULT>)&Read;
            var self = (Object*)NativeMemory.AllocZeroed((nuint)sizeof(Object));
            self->Vtable = vtable;
            self->References = 1;
            return self;
        }

        // Calls through the object's vtable, as CsWin32's generated IStream.Read does.
        public static long ComObjectThroughVtable()
        {
            Object* stream = Create();
            var addRef = (delegate* unmanaged[Stdcall]<Object*, uint>)stream->Vtable[1];
            var release = (delegate* unmanaged[Stdcall]<Object*, uint>)stream->Vtable[2];
            var read = (delegate* unmanaged[Stdcall]<Object*, void*, uint, uint*, HRESULT>)stream->Vtable[3];
            uint references = addRef(stream);
            byte* buffer = stackalloc byte[8];
            uint got;
            HRESULT first = read(stream, buffer, 5, &got);
            long sum = 0;
            for (int i = 0; i < got; i++) sum = sum * 10 + buffer[i];
            HRESULT second = read(stream, buffer, 5, &got);
            uint after = release(stream);
            return sum * 1000000 + first.Value * 100000 + second.Value * 10000 + got * 1000 + references * 10 + after;
        }

        // The platform-default unmanaged convention with plain words.
        public static long PlatformConvention()
        {
            var twice = (delegate* unmanaged<int, int>)&Twice;
            IntPtr stored = (IntPtr)twice;
            var loaded = (delegate* unmanaged<int, int>)stored;
            return loaded(21) * 1000 + twice(-4);
        }

        // A managed delegate's native pointer (decision 0130) called through a function pointer: the
        // pointer is a host token, so the call goes through the host back into the delegate.
        private delegate nint Procedure(nint window, uint message, nint wParam, nint lParam);
        private static Procedure s_procedure;

        public static long DelegatePointer()
        {
            int calls = 0;
            s_procedure = (window, message, wParam, lParam) => { calls++; return window + (nint)message * 10 + wParam * 100 + lParam; };
            IntPtr pointer = Marshal.GetFunctionPointerForDelegate(s_procedure);
            var call = (delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)pointer;
            long result = call(1, 2, 3, 4) * 1000 + call(5, 6, 7, -8);
            GC.KeepAlive(s_procedure);
            return result * 10 + calls;
        }
    }
}
