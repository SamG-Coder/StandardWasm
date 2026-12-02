using System;
using System.Runtime.InteropServices;

namespace PinnedByteArrays
{
    // `fixed (byte* p = array)` as C# 7.3 (netstandard2.0) emits it: the element address
    // `ldelema uint8` of element 0 is stored in a pinned `ref byte` local, after null and empty
    // checks (lane D2's repro on #275). Newer Roslyn pins the array local instead (decision 0105).
    public static unsafe class Probe
    {
        [DllImport("ole32.dll", ExactSpelling = true)] private static extern IntPtr CoTaskMemAlloc(UIntPtr size);
        [DllImport("ole32.dll", ExactSpelling = true)] private static extern void CoTaskMemFree(IntPtr block);

        private static byte[] Bytes(int count)
        {
            var bytes = new byte[count];
            for (int i = 0; i < count; i++) bytes[i] = (byte)(i * 13 + 5);
            return bytes;
        }

        public static int ReadThroughPin()
        {
            byte[] data = Bytes(32);
            int sum = 0;
            fixed (byte* p = data)
            {
                for (int i = 0; i < 32; i++) sum = sum * 31 + p[i];
            }
            return sum;
        }

        // Writes through the pointer are in the array after the fixed block.
        public static int WriteThroughPin()
        {
            byte[] data = Bytes(16);
            fixed (byte* p = data)
            {
                for (int i = 0; i < 16; i++) p[i] = (byte)(p[i] ^ 0x5a);
            }
            int sum = 0;
            for (int i = 0; i < 16; i++) sum = sum * 7 + data[i];
            return sum;
        }

        // A null or empty array pins to null.
        public static int NullAndEmpty()
        {
            byte[] none = null, empty = new byte[0];
            int result = 0;
            fixed (byte* p = none) result += p == null ? 1 : 0;
            fixed (byte* q = empty) result += q == null ? 10 : 0;
            return result;
        }

        private static void Fill(byte* destination, int count, byte value)
        {
            for (int i = 0; i < count; i++) destination[i] = (byte)(value + i);
        }

        public static int PassToCallee()
        {
            byte[] data = new byte[8];
            fixed (byte* p = data) Fill(p, 8, 40);
            return data[0] * 1000 + data[7];
        }

        // The pin stays live across P/Invokes (here served by the module heap), as before a native call.
        public static int AcrossPInvoke()
        {
            byte[] data = Bytes(12);
            fixed (byte* p = data)
            {
                IntPtr scratch = CoTaskMemAlloc((UIntPtr)12);
                byte* s = (byte*)scratch;
                for (int i = 0; i < 12; i++) s[i] = p[i];
                for (int i = 0; i < 12; i++) p[i] = (byte)(s[11 - i] + 1);
                CoTaskMemFree(scratch);
            }
            return data[0] * 1000 + data[11];
        }
    }
}
