using System;
using System.Runtime.InteropServices;

namespace ExplicitValueLocations
{
    // Guid(string)'s shape (#232, Stage 862): a GuidResult local, an explicit-layout struct with overlapping members, passed by `ref` to the
    // generic TryParseGuid<char>, which writes its members through the reference and calls the read-only SetFailure on it.
    [StructLayout(LayoutKind.Explicit)]
    public struct Result
    {
        [FieldOffset(0)] public int A;
        [FieldOffset(4)] public uint BC;
        [FieldOffset(4)] public ushort B;
        [FieldOffset(6)] public ushort C;
        [FieldOffset(8)] public int Style;

        public Result(int style) { this = default; Style = style; }

        // GuidResult.SetFailure is readonly: it reads the style and throws. Decision 0049 passes such a receiver by value.
        public readonly int Failure(int code) => -code * Style;

        // A write through another alias of the receiver's location is visible to `this` (decision 0238's location receiver).
        public readonly int Observe(ref Result other)
        {
            other.B = 0x77;
            return (int)BC + A;
        }
    }

    public static class Probe
    {
        private static bool TryFill<T>(ReadOnlySpan<T> text, ref Result result)
        {
            if (text.Length < 2) { result.Style = result.Failure(text.Length + 1); return false; }
            result.A = text.Length;
            result.B = 0x1234;
            result.C = 0xabcd;
            return true;
        }

        // Writes through the reference land in the caller's local, including the overlapping member BC.
        public static int ByRef()
        {
            var result = new Result(1);
            bool ok = TryFill("hello".AsSpan(), ref result);
            var failed = new Result(1);
            bool bad = TryFill("x".AsSpan(), ref failed);
            return unchecked((ok ? 1 : 0) + (bad ? 10 : 0) + result.A * 100 + (int)(result.BC % 100000) * 1000 + failed.Style * 7 + result.Style);
        }

        private static bool Hex(ReadOnlySpan<char> text, out int value)
        {
            value = text.Length * 0x101;
            return text.Length > 0;
        }

        // Guid.TryParseExactD's `out result._a`: a member's address inside the explicit value at the caller's location.
        private static bool TryFillOut(ReadOnlySpan<char> text, ref Result result)
        {
            if (!Hex(text, out result.A)) return false;
            result.B = (ushort)result.A;
            return Hex(text.Slice(1), out result.Style);
        }

        public static int FieldOut()
        {
            var result = new Result(3);
            bool ok = TryFillOut("abcd".AsSpan(), ref result);
            var empty = new Result(5);
            bool bad = TryFillOut(default, ref empty);
            return unchecked((ok ? 1 : 0) + (bad ? 2 : 0) + result.A * 10 + (int)result.BC * 3 + result.Style * 1000 + empty.Style * 100000);
        }

        // The same member address taken on a local.
        public static int LocalFieldOut()
        {
            var result = new Result(2);
            Hex("xyz".AsSpan(), out result.A);
            return result.A + result.Style * 100000 + (int)result.BC;
        }

        private static int ObserveThrough(ref Result result) => result.Observe(ref result);

        // The callee reads its receiver at the location after writing the same location through its argument.
        public static int AliasedReceiver()
        {
            var result = new Result(1);
            result.A = 5;
            result.C = 2;
            int seen = ObserveThrough(ref result);
            return seen * 1000 + result.B;
        }

        // Guid(string) itself, compared member by member (CompareTo) with the Guid built from its components, and with
        // neighbours that differ in the first and last member.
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
