using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HostVtableCalls
{
    // A managed IStream in native memory, built the way WinForms' COM-callable wrappers are: the object's
    // first word is a vtable whose slots are [UnmanagedCallersOnly] statics. Native code then calls it:
    // shlwapi's IStream_Read and IStream_Size call the stream's own Read and Stat, as GDI+ does when
    // Image.FromStream hands it a managed stream. In the browser, the host makes those calls through the
    // module's exported vtable dispatchers (decision 0148).
    public static unsafe class Kernels
    {
        private struct Stream
        {
            public void** Vtable;
            public int Position;
            public int Length;
            public int Failure;  // an HRESULT Read returns instead of reading, or 0
            public int Reads;
            public byte* Data;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static uint AddRef(Stream* self) => 1;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static uint Release(Stream* self) => 1;

        // ISequentialStream::Read(void* pv, ULONG cb, ULONG* pcbRead)
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static int Read(Stream* self, byte* buffer, uint count, uint* read)
        {
            self->Reads++;
            if (self->Failure != 0) return self->Failure;
            uint copied = 0;
            while (copied < count && self->Position < self->Length) buffer[copied++] = self->Data[self->Position++];
            if (read != null) *read = copied;
            return copied == count ? 0 : 1; // S_OK or S_FALSE
        }

        // IStream::Stat(STATSTG* pstatstg, DWORD grfStatFlag): only cbSize (offset 8 on x86) is filled.
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static int Stat(Stream* self, byte* statstg, uint flags)
        {
            *(ulong*)(statstg + 8) = (ulong)self->Length;
            *(uint*)(statstg + 4) = 2; // STGTY_STREAM
            return flags == 1 ? 0 : unchecked((int)0x80070057);
        }

        private static Stream* Create(int length, int failure)
        {
            void** vtable = (void**)NativeMemory.AllocZeroed((nuint)(14 * sizeof(void*)));
            vtable[1] = (delegate* unmanaged[Stdcall]<Stream*, uint>)&AddRef;
            vtable[2] = (delegate* unmanaged[Stdcall]<Stream*, uint>)&Release;
            vtable[3] = (delegate* unmanaged[Stdcall]<Stream*, byte*, uint, uint*, int>)&Read;
            vtable[12] = (delegate* unmanaged[Stdcall]<Stream*, byte*, uint, int>)&Stat;
            var stream = (Stream*)NativeMemory.AllocZeroed((nuint)sizeof(Stream));
            stream->Vtable = vtable;
            stream->Length = length;
            stream->Failure = failure;
            stream->Data = (byte*)NativeMemory.AllocZeroed((nuint)Math.Max(length, 1));
            for (int i = 0; i < length; i++) stream->Data[i] = (byte)(i * 3 + 1);
            return stream;
        }

        // A full read is S_OK; a successful short read is E_FAIL from IStream_Read.
        public static long ReadThroughShlwapi()
        {
            Stream* stream = Create(8, 0);
            byte* buffer = stackalloc byte[8];
            int first = IStream_Read(stream, buffer, 5);
            long digits = 0;
            for (int i = 0; i < 5; i++) digits = digits * 100 + buffer[i];
            int second = IStream_Read(stream, buffer, 5);
            return digits * 1000 + (first == 0 ? 100 : 0) + (second == unchecked((int)0x80004005) ? 10 : 0) +
                stream->Reads + stream->Position * 100000000000L;
        }

        // A failing Read's HRESULT comes back unchanged.
        public static long ReadFailure()
        {
            Stream* stream = Create(4, unchecked((int)0x80030005)); // STG_E_ACCESSDENIED
            byte* buffer = stackalloc byte[4];
            return IStream_Read(stream, buffer, 4) * 10L + stream->Reads;
        }

        public static long SizeThroughShlwapi()
        {
            Stream* stream = Create(1234, 0);
            ulong size = 0;
            int hr = IStream_Size(stream, &size);
            return hr * 100000L + (long)size;
        }

        [DllImport("shlwapi.dll", ExactSpelling = true)]
        private static extern int IStream_Read(void* stream, void* data, uint size);

        [DllImport("shlwapi.dll", ExactSpelling = true)]
        private static extern int IStream_Size(void* stream, ulong* size);
    }
}
