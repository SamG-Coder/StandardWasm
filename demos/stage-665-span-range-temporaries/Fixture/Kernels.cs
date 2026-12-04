using System;

namespace SpanRanges
{
    public static class Ranges
    {
        // System.Drawing's Font.Initialize: a leading '@' (a vertical font) is dropped from the family name.
        public static int FamilyName(string familyName)
        {
            ReadOnlySpan<char> name = familyName.AsSpan();
            if (name.Length > 1 && name[0] == '@')
            {
                // Font.Initialize's IL for `name = name[1..]`: a ref temporary over the span local.
                ref ReadOnlySpan<char> range = ref name;
                name = range.Slice(1, range.Length - 1);
            }
            return name.Length * 1000 + name[0];
        }

        public static int Middle(string text)
        {
            ReadOnlySpan<char> span = text.AsSpan();
            ref ReadOnlySpan<char> range = ref span;
            span = range.Slice(2, range.Length - 3);
            int last = span.Length - 1;
            return span.Length * 1000 + span[0] + span[last] * 3;
        }

        // Font.ToLogFont's vertical-font rewrite of LOGFONT.lfFaceName: shift the name right by one through
        // range temporaries, then write the '@' and the terminator.
        public static int VerticalFaceName(char[] buffer)
        {
            Span<char> faceName = buffer;
            ref Span<char> whole = ref faceName;
            Span<char> head = whole.Slice(0, whole.Length - 1);
            ref Span<char> rest = ref faceName;
            head.CopyTo(rest.Slice(1, rest.Length - 1));
            faceName[0] = '@';
            faceName[^1] = '\0';
            int hash = 0;
            foreach (char c in buffer) hash = hash * 31 + c;
            return hash;
        }

        // An explicit ref local read after a branch: not a straight-line range temporary.
        public static int AcrossBranch(string text, bool flag)
        {
            ReadOnlySpan<char> span = text.AsSpan();
            ref ReadOnlySpan<char> alias = ref span;
            if (flag) text = text + "!";
            return alias.Length + text.Length;
        }
    }

    public static class Kernels
    {
        public static int VerticalFamily() => Ranges.FamilyName("@Arial");

        public static int PlainFamily() => Ranges.FamilyName("Segoe UI");

        public static int RangeBothEnds() => Ranges.Middle("abcdefg");

        public static int VerticalFace() => Ranges.VerticalFaceName(new[] { 'A', 'r', 'i', 'a', 'l', 'x', 'y', 'z' });

        public static int RejectAcrossBranch() => Ranges.AcrossBranch("abc", true);
    }
}
