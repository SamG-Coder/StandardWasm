using System;
namespace BoxedEnumFormattable
{
    public enum Color { Red = 1, Green = 2, Blue = 300 }
    public enum Tiny : byte { A = 7, B = 200 }
    [Flags] public enum Anchor : short { None = 0, Top = 1, Bottom = 2, Left = 4 }
    public enum Neg : sbyte { M = -3 }
    // IFormattable.ToString(format, provider) on a boxed enum, as WinForms' type converters and object-typed formatting reach
    // it. Each kernel returns a checksum of the text, so Edge must produce the CLR's characters.
    public static class Kernels
    {
        private static int Sum(string s) { int h = s.Length * 1000; foreach (char c in s) h = h * 31 + c; return h; }
        private static string Text(object value, string format) => value is IFormattable f ? f.ToString(format, null) : "?";
        public static int Formats() => Sum(Text(Color.Blue, null) + "|" + Text(Color.Blue, "") + "|" + Text(Color.Blue, "D") + "|" + Text(Color.Blue, "x") + "|" + Text((Color)3, "F") + "|" + Text(Tiny.B, "g"));
        public static int Negatives() => Sum(Text(Neg.M, "X") + "|" + Text(Neg.M, "D") + "|" + Text(Neg.M, null));
        public static int FlagsEnum() => Sum(Text(Anchor.Top | Anchor.Left, "G") + "|" + Text(Anchor.None, "F") + "|" + Text((Anchor)8, "G"));
        public static int Invalid() { try { return Sum(Text(Color.Red, "Y")); } catch (FormatException) { return -1; } }
        public static int TooLong() { try { return Sum(Text(Color.Red, "DD")); } catch (FormatException) { return -2; } }
    }
}
