using System;
using System.Runtime.InteropServices;

namespace ReadWidths
{
    // MemoryMarshal.Read<T>(ReadOnlySpan<byte>) for the fixed-width scalars (#232: BinaryReader reads a .resources header
    // with it, Stage 840's stop). Each read is unaligned (odd offsets) and little-endian; results are compared with the x86 CLR.
    public static class Kernels
    {
        private static readonly byte[] s_bytes =
        {
            0x7f, 0x81, 0xfe, 0x12, 0x34, 0x56, 0x78, 0x9a, 0xbc, 0xde, 0xf0, 0x01, 0x80, 0x00, 0x00, 0xc0, 0x3f, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0xf8, 0xbf, 0x55,
        };

        private static ReadOnlySpan<byte> At(int offset) => new ReadOnlySpan<byte>(s_bytes, offset, s_bytes.Length - offset);

        public static int Int16Signed() => MemoryMarshal.Read<short>(At(1)) * 3 + MemoryMarshal.Read<short>(At(11));

        public static int UInt16() => MemoryMarshal.Read<ushort>(At(1)) + MemoryMarshal.Read<ushort>(At(12));

        public static int Int32() => MemoryMarshal.Read<int>(At(3)) ^ MemoryMarshal.Read<int>(At(9));

        public static int UInt32High() => (int)(MemoryMarshal.Read<uint>(At(5)) >> 7);

        public static int Int64()
        {
            long value = MemoryMarshal.Read<long>(At(1));
            return (int)(value >> 33) ^ (int)value;
        }

        public static int UInt64High() => (int)(MemoryMarshal.Read<ulong>(At(3)) >> 40);

        public static int Single() => (int)(MemoryMarshal.Read<float>(At(13)) * 1000);

        public static int Double() => (int)(MemoryMarshal.Read<double>(At(17)) * -1000);

        public static int TryReadShort() => MemoryMarshal.TryRead(At(24), out short value) ? value : -1;
    }
}
