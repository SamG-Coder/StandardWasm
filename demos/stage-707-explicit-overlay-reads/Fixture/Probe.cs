using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExplicitOverlayReads
{
    // Guid(string) [CoreLib MethodDef 5179] passes `ref GuidResult` (a struct local, IL 0x19 `ldloca.s 0`) to the
    // generic TryParseGuid<char>(ReadOnlySpan<char>, ref GuidResult), which fills it, then reads it back. The first
    // cases reproduce that shape with this assembly's own struct and generic method; the last ones are Guid itself.
    public struct Result
    {
        public int Value;
        public int Failure;
        public Result(int failure) { Value = 0; Failure = failure; }
        public void Fail(int code) => Failure = code;
    }

    // Guid(string)'s shape: the constructor fills a result struct through `ref`, then assigns `this` as a whole from
    // an instance method's return value (ldarg.0; ldloca; call ToPair; stobj Pair).
    public struct Pair
    {
        public int First, Second;
        public Pair(int first, int second) { First = first; Second = second; }

        public Pair(string text)
        {
            var result = new Result(1);
            Fill(text.Length, ref result);
            this = result.ToPair();
        }

        private static void Fill(int length, ref Result result) => result.Value = length;
    }

    // Guid's field mix: int, two shorts, eight bytes.
    public struct Wide
    {
        public int A; public short B, C; public byte D, E, F, G, H, I, J, K;

        public Wide(string text)
        {
            var result = new WideResult(1);
            result.A = text.Length;
            this = result.ToWideFields();
        }

        public Wide(int a, uint bc, uint defg, uint hijk)
        {
            var result = new WideResult(1);
            result.A = a;
            result.BC = bc;
            result.DEFG = defg;
            result.HIJK = hijk;
            this = result.ToWide();
        }

        // Guid(string)'s exact shape: a ref struct result filled through `ref` by a generic method, then reinterpreted.
        public Wide(string text, int style)
        {
            var result = new WideRefResult(style);
            WideParser.TryFill(text.AsSpan(), ref result);
            this = result.ToWide();
        }
    }

    public static class WideParser
    {
        public static bool TryFill<T>(ReadOnlySpan<T> text, ref WideRefResult result) where T : struct
        {
            result.A = text.Length;
            result.HIJK = 0x01020304;
            return true;
        }
    }

    // GuidResult's shape: explicit layout, overlapping members that store all 16 of Wide's bytes, then its own field.
    [StructLayout(LayoutKind.Explicit)]
    public struct WideResult
    {
        [FieldOffset(0)] public int A;
        [FieldOffset(4)] public uint BC;
        [FieldOffset(4)] public ushort B;
        [FieldOffset(6)] public ushort C;
        [FieldOffset(8)] public uint DEFG;
        [FieldOffset(8)] public ushort DE;
        [FieldOffset(8)] public byte D;
        [FieldOffset(10)] public ushort FG;
        [FieldOffset(12)] public uint HIJK;
        [FieldOffset(16)] public int Style;

        public WideResult(int style) { this = default; Style = style; }

        public readonly Wide ToWideFields() { var w = new Wide(); w.A = A; w.B = (short)B; w.K = (byte)(HIJK >> 24); return w; }

        // GuidResult.ToGuid's body: Wide's 16 bytes are this value's first 16.
        public Wide ToWide() => Unsafe.As<WideResult, Wide>(ref Unsafe.AsRef(in this));
    }

    // GuidResult is also a ref struct.
    [StructLayout(LayoutKind.Explicit)]
    public ref struct WideRefResult
    {
        [FieldOffset(0)] public int A;
        [FieldOffset(4)] public uint BC;
        [FieldOffset(4)] public ushort B;
        [FieldOffset(6)] public ushort C;
        [FieldOffset(8)] public uint DEFG;
        [FieldOffset(8)] public ushort DE;
        [FieldOffset(8)] public byte D;
        [FieldOffset(10)] public ushort FG;
        [FieldOffset(12)] public uint HIJK;
        [FieldOffset(16)] public int Style;

        public WideRefResult(int style) { this = default; Style = style; }

        // GuidResult.ToGuid's body: Wide's 16 bytes are this value's first 16.
        public Wide ToWide() => Unsafe.As<WideRefResult, Wide>(ref Unsafe.AsRef(in this));
    }

    // Bytes 9..14 are no member's: a reinterpretation would read bytes this value never stores.
    [StructLayout(LayoutKind.Explicit)]
    public struct GapResult
    {
        [FieldOffset(0)] public int A;
        [FieldOffset(4)] public uint BC;
        [FieldOffset(8)] public byte D;
        [FieldOffset(15)] public byte K;
        [FieldOffset(16)] public int Style;

        public Wide ToWide() => Unsafe.As<GapResult, Wide>(ref Unsafe.AsRef(in this));
    }

    public static class ResultExtensions
    {
        public static Pair ToPair(this Result result) => new Pair(result.Value, result.Failure);
    }

    public static class Probe
    {
        private static bool TryFill<T>(T unit, ref Result result) where T : struct
        {
            if (unit.Equals(default(T))) { result.Fail(9); return false; }
            result.Value = unit.GetHashCode() & 0xff;
            return true;
        }

        private static bool TryFillPlain(int unit, ref Result result)
        {
            if (unit == 0) { result.Fail(9); return false; }
            result.Value = unit;
            return true;
        }

        // A non-generic callee, the control.
        public static int PlainRef()
        {
            var result = new Result(1);
            bool ok = TryFillPlain(7, ref result);
            var failed = new Result(1);
            TryFillPlain(0, ref failed);
            return (ok ? 1000 : 0) + result.Value * 10 + result.Failure + failed.Failure * 100;
        }

        // The Guid shape: a generic static callee writes the caller's struct local through `ref`.
        public static int GenericRef()
        {
            var result = new Result(1);
            bool ok = TryFill(7, ref result);
            var failed = new Result(1);
            TryFill(0, ref failed);
            return (ok ? 1000 : 0) + result.Value * 10 + result.Failure + failed.Failure * 100;
        }

        // A struct constructor that assigns `this` from a call's result, as Guid(string) does.
        public static int WholeThis()
        {
            var pair = new Pair("abcd");
            Pair[] pairs = { new Pair("xy") };
            return pair.First * 100 + pair.Second * 10 + pairs[0].First;
        }

        public static int WideFields() { var w = new Wide("abc"); return w.A * 10 + w.K; }

        // Wide's fields from WideResult's overlapping members, little-endian, sign included (B, C are shorts).
        public static int WideCopy()
        {
            var w = new Wide(-7, 0xfffe0003u, 0x04030201u, 0x80706050u);
            return unchecked(w.A * 1000000 + w.B * 10000 + w.C * 100 + w.D + w.E * 3 + w.F * 5 + w.G * 7 +
                w.H * 11 + w.I * 13 + w.J * 17 + w.K * 19);
        }

        public static int WideRef() { var w = new Wide("abcde", 3); return w.A * 1000 + w.H * 100 + w.K; }

        // A value whose bytes 9..14 no member stores stays a located -2 at its ldobj.
        public static int WideGap() { var g = new GapResult(); g.A = 1; return g.ToWide().A; }

        public static int GuidParse()
        {
            var guid = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e");
            byte[] bytes = guid.ToByteArray();
            return bytes[0] * 10000 + bytes[15] * 10 + (guid == Guid.Empty ? 1 : 0);
        }

        public static int GuidFormats()
        {
            int result = 0;
            result += Guid.TryParse("{0f8fad5b-d9cb-469f-a165-70867728950e}", out var braces) ? 1 : 0;
            result += Guid.TryParse("0f8fad5bd9cb469fa16570867728950e", out var digits) && digits == braces ? 10 : 0;
            result += Guid.TryParse("not a guid", out var none) ? 0 : 100;
            try { _ = new Guid("xyz"); } catch (FormatException) { result += 1000; }
            return result + (none == Guid.Empty ? 10000 : 0);
        }
    }
}
