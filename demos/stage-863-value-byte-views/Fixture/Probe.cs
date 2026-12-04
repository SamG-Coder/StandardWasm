using System;
using System.Runtime.InteropServices;

namespace ValueByteViews
{
    // .NET 10's Guid.TryParseExactD shape (#232, Stage 863): `MemoryMarshal.AsBytes(new Span<GuidResult>(ref result))`, a writable
    // byte view of an explicit-layout value at the caller's location, indexed byte by byte. Result mixes a merged 8-byte slot (BC
    // over B and C) with byte, 16-bit and int members that have their own slots, and its members cover all 16 bytes.
    [StructLayout(LayoutKind.Explicit)]
    public struct Result
    {
        [FieldOffset(0)] public int A;
        [FieldOffset(4)] public uint BC;
        [FieldOffset(4)] public ushort B;
        [FieldOffset(6)] public ushort C;
        [FieldOffset(8)] public byte D;
        [FieldOffset(9)] public byte E;
        [FieldOffset(10)] public ushort FG;
        [FieldOffset(12)] public int Style;

        public Result(int style) { this = default; Style = style; }
    }

    public static class Probe
    {
        private static int Members(in Result r) =>
            unchecked(r.A * 31 + (int)r.BC * 17 + r.B * 13 + r.C * 11 + r.D * 7 + r.E * 5 + r.FG * 3 + r.Style);

        private static void Fill(ref Result result, int seed)
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(new Span<Result>(ref result));
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * 17 + seed);
        }

        private static int Sum(ref Result result)
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(new Span<Result>(ref result));
            int sum = 0;
            for (int i = 0; i < bytes.Length; i++) sum = unchecked(sum * 3 + bytes[i]);
            return sum;
        }

        // Every byte written through the view lands in the member that holds it, little-endian.
        public static int WriteBytes()
        {
            var result = new Result(9);
            Fill(ref result, 1);
            return Members(result);
        }

        // Every member's bytes read back through the view.
        public static int ReadBytes()
        {
            var result = new Result(-5) { A = 0x01020304, B = 0xa1b2, C = 0x0c0d, D = 0xfe, E = 0x7f, FG = 0x8001 };
            return Sum(ref result);
        }

        private static int Alias(ref Result result, ref int a)
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(new Span<Result>(ref result));
            a = 0x01020304;                 // another alias of the same location writes while the view is live
            int seen = bytes[1];            // 0x03
            bytes[2] = 0x99;                // A becomes 0x01990304
            result.Style = bytes[0] + 1000; // 0x04 + 1000
            return seen;
        }

        // The view and a member reference share the value cell, both ways.
        public static int AliasedView()
        {
            var result = new Result(1);
            int seen = Alias(ref result, ref result.A);
            return unchecked(seen * 100000 + result.A % 100000 + result.Style * 7);
        }

        // A local's own view: its address makes it a frame cell.
        public static int LocalView()
        {
            var result = new Result(3);
            Span<byte> bytes = MemoryMarshal.AsBytes(new Span<Result>(ref result));
            bytes[8] = 0x42;
            bytes[11] = 0x80;
            bytes[12] = 0x10;
            return unchecked(result.D * 1000 + result.FG + result.Style * 10);
        }

        private static void Past(ref Result result)
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(new Span<Result>(ref result));
            int past = bytes.Length;
            bytes[past] = 1;
        }

        // Indexing past sizeof(T) throws IndexOutOfRangeException, as the CLR's span does.
        public static int OutOfRange()
        {
            var result = new Result(4);
            try { Past(ref result); return -1; }
            catch (IndexOutOfRangeException) { return 2 + result.Style; }
        }

        private static void Set(ref byte target, int value) => target = (byte)value;

        private static int Get(ref byte source) => source;

        // 4096-byte rounds of byte location writes and reads (stind.i1 and ldind.u1 through `ref byte`), the accesses a byte view
        // routes through the byte projection helpers once the module has one (bench.mjs times both entries in Edge).
        private static int Rounds(int rounds)
        {
            var data = new byte[4096];
            int sum = 0;
            for (int round = 0; round < rounds; round++)
                for (int i = 0; i < data.Length; i++)
                {
                    Set(ref data[i], i + round);
                    sum = unchecked(sum + Get(ref data[i ^ 1]));
                }
            return sum;
        }

        public static int ByteWrites() => Rounds(256);

        // The same work in a module that also has a byte view, so every byte location access tests for the view's owner kind.
        public static int ByteWritesWithView()
        {
            var result = new Result(1);
            Fill(ref result, 2);
            return unchecked(Rounds(256) + result.D);
        }

        // Guid(string) itself, compared member by member with the Guid built from its components and with two neighbours.
        public static int GuidParse()
        {
            var guid = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e");
            var expected = new Guid(0x0f8fad5b, unchecked((short)0xd9cb), 0x469f, 0xa1, 0x65, 0x70, 0x86, 0x77, 0x28, 0x95, 0x0e);
            var lowerLast = new Guid(0x0f8fad5b, unchecked((short)0xd9cb), 0x469f, 0xa1, 0x65, 0x70, 0x86, 0x77, 0x28, 0x95, 0x0d);
            var higherFirst = new Guid(0x0f8fad5c, unchecked((short)0xd9cb), 0x469f, 0xa1, 0x65, 0x70, 0x86, 0x77, 0x28, 0x95, 0x0e);
            return 1000 + guid.CompareTo(expected) * 100 + guid.CompareTo(lowerLast) * 10 + guid.CompareTo(higherFirst);
        }
    }
}
