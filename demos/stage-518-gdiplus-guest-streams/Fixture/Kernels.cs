using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 518 (#448 phase 3, #329 lane C2, decision 0207): GDI+ decodes PNG and BMP data from an IStream the
    // program implements itself, the way WinForms' managed stream wrapper behind Image.FromStream does: a native
    // object whose first word is a vtable of [UnmanagedCallersOnly] stdcall statics. On Windows the real GDI+ calls
    // whichever slots it needs; in the browser the GDI+ host reads it through ISequentialStream::Read.
    public static unsafe class Kernels
    {
        static readonly byte[] Png = { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, 0, 0, 0, 7, 0, 0, 0, 5, 8, 2, 0, 0, 0, 6, 248, 97, 143, 0, 0, 0, 103, 73, 68, 65, 84, 120, 156, 99, 178, 106, 60, 145, 191, 237, 239, 146, 215, 70, 55, 21, 210, 249, 66, 231, 56, 119, 93, 172, 216, 207, 198, 92, 183, 232, 104, 68, 196, 141, 248, 251, 241, 79, 83, 83, 115, 114, 114, 138, 138, 62, 85, 254, 172, 100, 73, 76, 76, 244, 207, 243, 175, 246, 7, 131, 235, 83, 159, 44, 242, 95, 239, 255, 145, 33, 118, 201, 235, 157, 12, 238, 162, 49, 139, 11, 119, 252, 63, 43, 18, 173, 89, 176, 189, 245, 140, 48, 227, 62, 86, 159, 76, 12, 0, 0, 95, 203, 50, 166, 65, 171, 245, 128, 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 };
        static readonly byte[] Bmp = { 66, 77, 174, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0, 40, 0, 0, 0, 7, 0, 0, 0, 5, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 120, 0, 0, 0, 196, 14, 0, 0, 196, 14, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 239, 205, 137, 48, 144, 80, 113, 83, 23, 178, 22, 222, 243, 217, 165, 52, 156, 108, 117, 95, 51, 0, 0, 0, 138, 158, 198, 196, 76, 92, 254, 250, 242, 56, 168, 136, 114, 86, 30, 172, 4, 180, 230, 178, 74, 0, 0, 0, 37, 111, 3, 88, 8, 104, 139, 161, 205, 190, 58, 50, 241, 211, 151, 36, 108, 252, 87, 5, 97, 0, 0, 0, 192, 64, 64, 236, 196, 116, 24, 72, 168, 68, 204, 220, 112, 80, 16, 156, 212, 68, 200, 88, 120, 0, 0, 0, 91, 17, 125, 128, 128, 128, 165, 239, 131, 202, 94, 134, 239, 205, 137, 20, 60, 140, 57, 171, 143, 0, 0, 0 };

        [DllImport("gdiplus")] static extern int GdipCreateBitmapFromStream(Stream* stream, IntPtr* bitmap);
        [DllImport("gdiplus")] static extern int GdipLoadImageFromStream(Stream* stream, IntPtr* image);
        [DllImport("gdiplus")] static extern int GdipGetImageWidth(IntPtr image, int* width);
        [DllImport("gdiplus")] static extern int GdipGetImageHeight(IntPtr image, int* height);
        [DllImport("gdiplus")] static extern int GdipGetImagePixelFormat(IntPtr image, int* format);
        [DllImport("gdiplus")] static extern int GdipBitmapGetPixel(IntPtr bitmap, int x, int y, int* argb);
        [DllImport("gdiplus")] static extern int GdipDisposeImage(IntPtr image);

        public struct Stream
        {
            public void** Vtable;
            public byte* Data;
            public int Length, Position, References;
        }

        const int SOk = 0, SFalse = 1, ENoInterface = unchecked((int)0x80004002), ENotImpl = unchecked((int)0x80004001);
        const int EInvalidArg = unchecked((int)0x80070057), StgInvalidFunction = unchecked((int)0x80030001);

        // IUnknown {00000000-0000-0000-C000-000000000046}, ISequentialStream {0c733a30-2a1c-11ce-ade5-00aa0044773d},
        // IStream {0000000c-0000-0000-C000-000000000046}: compared as four words.
        static bool Is(Guid* iid, uint a, uint b, uint c, uint d)
        {
            uint* words = (uint*)iid;
            return words[0] == a && words[1] == b && words[2] == c && words[3] == d;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int QueryInterface(Stream* self, Guid* iid, void** result)
        {
            if (result == null) return EInvalidArg;
            if (Is(iid, 0, 0, 0xC0, 0x46000000) || Is(iid, 0x0c733a30, 0x11ce2a1c, 0xaa00e5ad, 0x3d774400) ||
                Is(iid, 0x0000000c, 0, 0xC0, 0x46000000))
            {
                self->References++;
                *result = self;
                return SOk;
            }
            *result = null;
            return ENoInterface;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static uint AddRef(Stream* self) => (uint)++self->References;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static uint Release(Stream* self) => (uint)--self->References;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Read(Stream* self, byte* buffer, uint count, uint* read)
        {
            uint copied = 0;
            while (copied < count && self->Position < self->Length) buffer[copied++] = self->Data[self->Position++];
            if (read != null) *read = copied;
            return copied == count ? SOk : SFalse;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Write(Stream* self, byte* buffer, uint count, uint* written) => StgInvalidFunction;

        // Seek(LARGE_INTEGER move, DWORD origin, ULARGE_INTEGER* position): on x86 the by-value 64-bit move is two
        // stack words, low then high.
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Seek(Stream* self, uint moveLow, int moveHigh, uint origin, ulong* position)
        {
            long move = (long)moveHigh << 32 | moveLow;
            long target = origin == 0 ? move : origin == 1 ? self->Position + move : origin == 2 ? self->Length + move : -1;
            if (target < 0 || target > int.MaxValue) return StgInvalidFunction;
            self->Position = (int)target;
            if (position != null) *position = (ulong)target;
            return SOk;
        }

        // CsWin32's IStream.Seek, as WinForms' managed stream declares it: the move as one long. On x86 it is the same
        // two stack words as the split declaration above.
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int SeekLong(Stream* self, long move, uint origin, ulong* position)
        {
            long target = origin == 0 ? move : origin == 1 ? self->Position + move : origin == 2 ? self->Length + move : -1;
            if (target < 0 || target > int.MaxValue) return StgInvalidFunction;
            self->Position = (int)target;
            if (position != null) *position = (ulong)target;
            return SOk;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int SetSize(Stream* self, uint sizeLow, uint sizeHigh) => ENotImpl;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int CopyTo(Stream* self, void* target, uint countLow, uint countHigh, ulong* read, ulong* written) => ENotImpl;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Commit(Stream* self, uint flags) => SOk;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Revert(Stream* self) => ENotImpl;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int LockRegion(Stream* self, uint offsetLow, uint offsetHigh, uint countLow, uint countHigh, uint type) => ENotImpl;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int UnlockRegion(Stream* self, uint offsetLow, uint offsetHigh, uint countLow, uint countHigh, uint type) => ENotImpl;

        // Stat(STATSTG*, DWORD flag): the x86 STATSTG is 72 bytes; type at 4 (STGTY_STREAM) and cbSize at 8.
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Stat(Stream* self, byte* stat, uint flag)
        {
            if (stat == null) return EInvalidArg;
            for (int i = 0; i < 72; i++) stat[i] = 0;
            *(int*)(stat + 4) = 2;
            *(long*)(stat + 8) = self->Length;
            return SOk;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        static int Clone(Stream* self, Stream** clone) => ENotImpl;

        static Stream* Create(byte[] bytes) => Create(bytes, false);

        static Stream* Create(byte[] bytes, bool longSeek)
        {
            void** vtable = (void**)NativeMemory.AllocZeroed((nuint)(14 * sizeof(void*)));
            vtable[0] = (delegate* unmanaged[Stdcall]<Stream*, Guid*, void**, int>)&QueryInterface;
            vtable[1] = (delegate* unmanaged[Stdcall]<Stream*, uint>)&AddRef;
            vtable[2] = (delegate* unmanaged[Stdcall]<Stream*, uint>)&Release;
            vtable[3] = (delegate* unmanaged[Stdcall]<Stream*, byte*, uint, uint*, int>)&Read;
            vtable[4] = (delegate* unmanaged[Stdcall]<Stream*, byte*, uint, uint*, int>)&Write;
            if (longSeek) vtable[5] = (delegate* unmanaged[Stdcall]<Stream*, long, uint, ulong*, int>)&SeekLong;
            else vtable[5] = (delegate* unmanaged[Stdcall]<Stream*, uint, int, uint, ulong*, int>)&Seek;
            vtable[6] = (delegate* unmanaged[Stdcall]<Stream*, uint, uint, int>)&SetSize;
            vtable[7] = (delegate* unmanaged[Stdcall]<Stream*, void*, uint, uint, ulong*, ulong*, int>)&CopyTo;
            vtable[8] = (delegate* unmanaged[Stdcall]<Stream*, uint, int>)&Commit;
            vtable[9] = (delegate* unmanaged[Stdcall]<Stream*, int>)&Revert;
            vtable[10] = (delegate* unmanaged[Stdcall]<Stream*, uint, uint, uint, uint, uint, int>)&LockRegion;
            vtable[11] = (delegate* unmanaged[Stdcall]<Stream*, uint, uint, uint, uint, uint, int>)&UnlockRegion;
            vtable[12] = (delegate* unmanaged[Stdcall]<Stream*, byte*, uint, int>)&Stat;
            vtable[13] = (delegate* unmanaged[Stdcall]<Stream*, Stream**, int>)&Clone;
            var self = (Stream*)NativeMemory.AllocZeroed((nuint)sizeof(Stream));
            self->Vtable = vtable;
            self->Data = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
            for (int i = 0; i < bytes.Length; i++) self->Data[i] = bytes[i];
            self->Length = bytes.Length;
            self->References = 1;
            return self;
        }

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        // Status, size, pixel format and every GetPixel value, hashed.
        static long Decode(byte[] bytes, bool load, bool longSeek = false)
        {
            Start();
            Stream* stream = Create(bytes, longSeek);
            IntPtr image;
            int status = load ? GdipLoadImageFromStream(stream, &image) : GdipCreateBitmapFromStream(stream, &image);
            long hash = Mix(17, status);
            if (status != 0) return hash;
            int width, height, format, argb;
            GdipGetImageWidth(image, &width);
            GdipGetImageHeight(image, &height);
            GdipGetImagePixelFormat(image, &format);
            hash = Mix(Mix(Mix(hash, width), height), format);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    GdipBitmapGetPixel(image, x, y, &argb);
                    hash = Mix(hash, argb);
                }
            GdipDisposeImage(image);
            return hash;
        }

        public static long PngFromGuestStream() => Decode(Png, false);
        public static long BmpFromGuestStream() => Decode(Bmp, false);
        public static long PngImageFromGuestStream() => Decode(Png, true);

        // The same stream with CsWin32's Seek(long dlibMove, ...) slot (decision 0207 amendment).
        public static long BmpThroughLongSeek() => Decode(Bmp, false, true);

        // Not every byte at the start: GDI+ reads from the stream's current position.
        public static long BmpAfterSkippedPrefix()
        {
            var padded = new byte[Bmp.Length + 3];
            padded[0] = 1; padded[1] = 2; padded[2] = 3;
            for (int i = 0; i < Bmp.Length; i++) padded[i + 3] = Bmp[i];
            Start();
            Stream* stream = Create(padded);
            stream->Position = 3;
            IntPtr image;
            int status = GdipCreateBitmapFromStream(stream, &image);
            long hash = Mix(19, status);
            if (status != 0) return hash;
            int argb;
            GdipBitmapGetPixel(image, 1, 1, &argb);
            GdipDisposeImage(image);
            return Mix(hash, argb);
        }
    }
}
