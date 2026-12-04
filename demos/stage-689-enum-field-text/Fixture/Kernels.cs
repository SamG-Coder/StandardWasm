using System;

namespace EnumFieldText
{
    [Flags]
    public enum Style { Regular = 0, Bold = 1, Italic = 2, Underline = 4 }

    public enum Size : long { Small = 1, Huge = 1L << 40 }

    // The shape of System.Drawing's Font: an enum field formatted by name, which C# compiles to
    // `ldarg.0; ldflda _style; constrained. Style; callvirt Object::ToString`.
    public sealed class Face
    {
        private Style _style; // not readonly: C# then takes the field address itself, as Font does
        private Size _size;
        public Face(Style style, Size size) { _style = style; _size = size; }
        public string StyleText() => _style.ToString();
        public string SizeText() => _size.ToString();
    }

    // Compiled strictly: every kernel builds and must return the x86 CLR's value.
    public static class Kernels
    {
        private static int Digest(string text)
        {
            int digest = text.Length;
            foreach (char c in text) digest = unchecked(digest * 31 + c);
            return digest;
        }

        public static int SingleName() => Digest(new Face(Style.Bold, Size.Small).StyleText());

        public static int ZeroName() => Digest(new Face(Style.Regular, Size.Small).StyleText());

        // A [Flags] combination prints its names joined by ", ".
        public static int FlagsCombination() => Digest(new Face(Style.Bold | Style.Underline, Size.Small).StyleText());

        // A value with no name prints its number.
        public static int UndefinedValue() => Digest(new Face((Style)8, Size.Small).StyleText());

        public static int LongEnum() => Digest(new Face(Style.Italic, Size.Huge).SizeText());

        // Bits no name covers: the whole value prints as a number.
        public static int PartlyNamed() => Digest(new Face(Style.Bold | (Style)8, Size.Small).StyleText());

        // The same formatting from a local's address (ldloca), all three flags.
        public static int LocalCombination()
        {
            var style = Style.Bold | Style.Italic | Style.Underline;
            return Digest(style.ToString());
        }
    }
}
