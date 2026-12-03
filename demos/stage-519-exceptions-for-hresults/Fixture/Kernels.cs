using System;
using System.IO;
using System.Runtime.InteropServices;

namespace HResultExceptions
{
    // Stage 519 (#329 lane C2, decision 0208): Marshal.GetExceptionForHR and ThrowExceptionForHR, which WinForms reaches
    // through HRESULT.ThrowOnFailure. Each kernel hashes the exception's kind, HResult and Message, so Edge must
    // reproduce the x86 CLR's type, code and text exactly.
    public static class Kernels
    {
        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        // FNV-1a over the message's UTF-16 units.
        static long Text(string text)
        {
            long hash = unchecked((long)14695981039346656037UL);
            foreach (char unit in text) hash = unchecked((hash ^ unit) * 1099511628211L);
            return hash;
        }

        // Most-derived first.
        static int Kind(Exception e) =>
            e is COMException ? 1 : e is ArgumentOutOfRangeException ? 2 : e is ArgumentException ? 3 :
            e is InvalidCastException ? 4 : e is NullReferenceException ? 5 : e is NotImplementedException ? 6 :
            e is PlatformNotSupportedException ? 7 : e is NotSupportedException ? 8 : e is OutOfMemoryException ? 9 :
            e is InvalidOperationException ? 10 : e is UnauthorizedAccessException ? 11 : e is FileNotFoundException ? 12 :
            e is DirectoryNotFoundException ? 13 : e is IOException ? 14 : e is FormatException ? 15 :
            e is OverflowException ? 16 : e is DivideByZeroException ? 17 : e is IndexOutOfRangeException ? 18 :
            e is OperationCanceledException ? 19 : e is SystemException ? 20 : 21;

        static long Describe(Exception e) => e == null ? -1 : Mix(Mix(Kind(e), e.HResult), Text(e.Message));

        static long For(uint hr) => Describe(Marshal.GetExceptionForHR(unchecked((int)hr)));

        // Mapped types with the type's own message.
        public static long InvalidArgument() => For(0x80070057);
        public static long NullPointer() => For(0x80004003);
        public static long NotImplemented() => For(0x80004001);
        public static long NoInterface() => For(0x80004002);
        public static long OutOfMemory() => For(0x8007000E);
        public static long ArgumentOutOfRange() => For(0x80131502);
        public static long InvalidOperation() => For(0x80131509);
        public static long NotSupported() => For(0x80131515);
        public static long Format() => For(0x80131537);
        public static long Overflow() => For(0x80131516);
        public static long DivideByZero() => For(0x80020012);
        public static long PlainException() => For(0x80131500);

        // Mapped types with the system message and the HRESULT suffix.
        public static long AccessDenied() => For(0x80070005);
        public static long PathNotFound() => For(0x80070003);

        // COMException: the system message with its symbolic name, without one, E_FAIL's own text, and none.
        public static long Abort() => For(0x80004004);
        public static long Unexpected() => For(0x8000FFFF);
        public static long InvalidHandle() => For(0x80070006);
        public static long InvalidWindowHandle() => For(0x80070578);
        public static long DispatchOverflow() => For(0x8002000A);
        public static long Fail() => For(0x80004005);
        public static long BareCode() => For(0x8004FFFE);

        // S_OK and S_FALSE are not failures: no exception.
        public static long Success() => For(0) + For(1) * 10;

        // ThrowExceptionForHR throws the same exception.
        public static long Thrown()
        {
            try { Marshal.ThrowExceptionForHR(unchecked((int)0x80070057)); return 0; }
            catch (ArgumentException e) { return Describe(e); }
        }
    }
}
