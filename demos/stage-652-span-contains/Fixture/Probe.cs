using System;
using System.Runtime.Versioning;

namespace SpanContains
{
    // MemoryExtensions.Contains<T>(ReadOnlySpan<T>, T) (CoreLib MethodDef 6509) reinterprets the span through
    // MemoryMarshal.GetReference and Unsafe.As<char, short>. FrameworkName..ctor calls it for ','. The cases
    // compare char spans over strings, arrays and slices, with one and two needles.
    public static class Probe
    {
        // Found, missing, and the last unit.
        public static int ContainsString()
        {
            ReadOnlySpan<char> text = "alpha,beta".AsSpan();
            return (text.Contains(',') ? 1 : 0) + (text.Contains(';') ? 10 : 0) + (text.Contains('a') ? 100 : 0);
        }

        // An empty span contains nothing, including the default char.
        public static int ContainsEmpty()
        {
            ReadOnlySpan<char> text = default;
            return (text.Contains('\0') ? 1 : 0) + ("".AsSpan().Contains('x') ? 10 : 0) + text.Length;
        }

        // A slice excludes the units outside it.
        public static int ContainsSlice()
        {
            ReadOnlySpan<char> text = "x=1;y=2".AsSpan();
            return (text.Slice(0, 3).Contains(';') ? 1 : 0) + (text.Slice(3).Contains(';') ? 10 : 0) +
                (text.Slice(4).Contains('x') ? 100 : 0);
        }

        // A span over a char[] sees later stores to the array.
        public static int ContainsArray()
        {
            char[] units = { 'a', 'b', 'c' };
            ReadOnlySpan<char> view = units;
            bool before = view.Contains('z');
            units[1] = 'z';
            return (before ? 1 : 0) + (view.Contains('z') ? 10 : 0);
        }

        // Units above 0x7f and surrogates compare as UTF-16 code units.
        public static int ContainsWide()
        {
            ReadOnlySpan<char> text = "café 😀".AsSpan();
            return (text.Contains('é') ? 1 : 0) + (text.Contains('\ude00') ? 10 : 0) + (text.Contains('É') ? 100 : 0);
        }

        // ContainsAny with two needles.
        public static int ContainsAnyTwo()
        {
            ReadOnlySpan<char> text = "key=value".AsSpan();
            return (text.ContainsAny('=', ':') ? 1 : 0) + (text.ContainsAny(';', ':') ? 10 : 0);
        }

        // IndexOfAny with three needles (CoreLib 6602, a startup trap), including units above 0x7f.
        public static int IndexOfAnyThree()
        {
            ReadOnlySpan<char> path = "C:/dir\\file.txt".AsSpan();
            return path.IndexOfAny('\\', '/', ':') * 100 + path.Slice(3).IndexOfAny('.', '\u00e9', 'x') * 10 +
                ("abc".AsSpan().IndexOfAny('x', 'y', 'z') + 1);
        }

        // IndexOfAny over a span of needles (CoreLib 6604): one, two, three, five and zero needles; a stackalloc'd view.
        public static int IndexOfAnySpan()
        {
            ReadOnlySpan<char> text = "key=value;other".AsSpan();
            Span<char> needles = stackalloc char[5];
            "#;=,!".AsSpan().CopyTo(needles);
            return text.IndexOfAny(";".AsSpan()) * 10000 + text.IndexOfAny("=;".AsSpan()) * 1000 +
                text.IndexOfAny("xyv".AsSpan()) * 100 + text.IndexOfAny(needles) * 10 +
                (text.IndexOfAny(ReadOnlySpan<char>.Empty) + 1) + ("abc".AsSpan().IndexOfAny("xyz".AsSpan()) + 1) * 3;
        }

        // CoreLib's caller (Stage 642).
        public static int FrameworkNameParse()
        {
            var name = new FrameworkName(".NETFramework,Version=v4.8");
            return name.Version.Major * 100 + name.Version.Minor * 10 + name.Identifier.Length;
        }

        public static int FrameworkNameProfile()
        {
            var name = new FrameworkName(".NETFramework, Version=v4.0, Profile=Client");
            return name.Profile.Length * 1000 + name.Version.Major * 10 + name.Version.Minor;
        }
    }
}
