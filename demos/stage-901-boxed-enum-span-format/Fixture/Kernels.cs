using System;
namespace BoxedEnumSpanFormat
{
    public enum Color { Red = 1, Green = 2, Blue = 300 }
    public enum Tiny : byte { A = 7, B = 200 }
    [Flags] public enum Anchor : short { None = 0, Top = 1, Bottom = 2, Left = 4 }
    public enum Neg : sbyte { M = -3 }
    public enum Wide : long { W = -2 }
    // string.Format reaches ISpanFormattable.TryFormat on a boxed enum (ValueStringBuilder.AppendFormatHelper), as WinForms
    // messages and designer text do. Each kernel returns a checksum of the text, so Edge must produce the CLR's characters.
    public static class Kernels
    {
        private static int Sum(string s) { int h = s.Length * 1000; foreach (char c in s) h = h * 31 + c; return h; }
        public static int General() => Sum(string.Format("{0}|{1}|{2}|{3}", Color.Blue, Tiny.A, Anchor.Top | Anchor.Left, (Color)42));
        public static int Letters() => Sum(string.Format("{0:D}|{0:d}|{0:X}|{0:x}|{0:G}|{0:g}|{0:F}|{0:f}", Color.Blue));
        public static int Hex() => Sum(string.Format("{0:X}|{1:X}|{2:X}|{3:X}|{4:X}", Tiny.B, Anchor.Top, Neg.M, Wide.W, Color.Red));
        public static int FlagsFormat() => Sum(string.Format("{0:F}|{1:F}|{2:F}", (Color)3, (Color)5, Anchor.Top | Anchor.Bottom));
        public static int Decimals() => Sum(string.Format("{0:D}|{1:D}|{2:D}", Neg.M, Wide.W, Tiny.B));
        public static int Invalid() { try { return Sum(string.Format("{0:Q}", Color.Red)); } catch (FormatException) { return -1; } }
        public static int Destinations()
        {
            object value = Color.Blue;
            if (!(value is ISpanFormattable formattable)) return -9;
            var small = new char[3]; var exact = new char[4];
            bool fitsSmall = formattable.TryFormat(small, out int smallWritten, default, null);
            bool fitsExact = formattable.TryFormat(exact, out int exactWritten, "".AsSpan(), null);
            bool hex = formattable.TryFormat(new char[8], out int hexWritten, "X".AsSpan(), null);
            return (fitsSmall ? 1000 : 0) + smallWritten * 100 + (fitsExact ? 10 : 0) + exactWritten + (hex ? 100000 : 0) + hexWritten * 10000 +
                (new string(exact) == "Blue" ? 5000000 : 0);
        }
    }
}
