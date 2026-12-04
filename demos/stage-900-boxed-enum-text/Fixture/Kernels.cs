using System;

namespace BoxedEnumText
{
    public enum Color { Red = 1, Green = 2, Blue = 300 }
    public enum Tiny : byte { A = 7, B = 200 }
    public enum Wide : long { Big = 5_000_000_000, Small = -2 }
    public enum Negative : sbyte { Minus = -3 }

    [Flags]
    public enum Anchor : short { None = 0, Top = 1, Bottom = 2, Left = 4, TopLeft = 5 }

    // Object.ToString on a boxed enum, as WinForms reaches it through object-typed formatting and string concatenation.
    // Each kernel returns a checksum of the text, so Edge must produce exactly the CLR's characters.
    public static class Kernels
    {
        private static int Checksum(string text)
        {
            int hash = text.Length * 1000;
            foreach (char c in text) hash = hash * 31 + c;
            return hash;
        }

        private static string Text(object value) => value.ToString();

        public static int DeclaredNames() =>
            Checksum(Text(Color.Blue) + "|" + Text(Tiny.A) + "|" + Text(Negative.Minus) + "|" + Text(Wide.Big) + "|" + Text(Wide.Small));

        public static int UnnamedValues() => Checksum(Text((Color)42) + "|" + Text((Tiny)9) + "|" + Text((Negative)(-100)));

        public static int FlagsCombinations() =>
            Checksum(Text(Anchor.Top | Anchor.Bottom) + "|" + Text(Anchor.TopLeft) + "|" + Text(Anchor.None) + "|" + Text((Anchor)64) +
                "|" + Text(Anchor.Left | Anchor.Bottom));

        public static int Concatenation() => Checksum("color=" + (object)Color.Green + ", anchor=" + (object)(Anchor.Top | Anchor.Left));
    }
}
