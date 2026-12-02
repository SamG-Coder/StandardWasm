using System;

namespace SpanSearchSlices;

// Slices whose arguments are computed from searches over the same span, as in
// System.Type.FilterNameImpl: name.Slice(name.LastIndexOf('+') + 1).
public static class Probe
{
    private static int Hash(ReadOnlySpan<char> text)
    {
        int hash = text.Length;
        foreach (char c in text) hash = hash * 31 + c;
        return hash;
    }

    private static int AfterLast(string text, char separator)
    {
        ReadOnlySpan<char> name = text;
        name = name.Slice(name.LastIndexOf(separator) + 1);
        return Hash(name);
    }

    public static int NestedName() => AfterLast("Outer+Middle+Inner", '+');

    public static int NoSeparator() => AfterLast("Plain", '+');

    public static int TrailingSeparator() => AfterLast("Ends+", '+');

    public static int EmptyText() => AfterLast("", '+');

    public static int LeadingSeparator() => AfterLast("+Lead", '+');

    public static int LastOfEither()
    {
        ReadOnlySpan<char> path = "dir/sub:file.txt";
        path = path.Slice(path.LastIndexOfAny('/', ':') + 1);
        return Hash(path);
    }

    public static int FirstIndex()
    {
        ReadOnlySpan<char> text = "a.b.c";
        text = text.Slice(text.IndexOf('.') + 1);
        return Hash(text);
    }

    public static int BoundedByLength()
    {
        ReadOnlySpan<char> text = "abcdef";
        text = text.Slice(text.IndexOf('b'), Math.Min(3, text.Length));
        return Hash(text);
    }

    public static int LastIndexValue()
    {
        ReadOnlySpan<char> text = "a+b+c";
        return text.LastIndexOf('+') * 100 + text.LastIndexOf('z') + text.LastIndexOfAny('a', 'b');
    }

    // FilterNameImpl tests for a trailing '*' with MemoryExtensions.EndsWith<char>.
    private static int Edges(string text) =>
        (text.AsSpan().EndsWith('*') ? 1 : 0) + (text.AsSpan().StartsWith('*') ? 2 : 0);

    public static int EdgeChecks() =>
        Edges("Prefix*") + 10 * Edges("*Suffix") + 100 * Edges("*") + 1000 * Edges("") + 10000 * Edges("plain");
}
