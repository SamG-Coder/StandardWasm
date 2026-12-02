using System;

namespace BoolSpans;

// Span<bool> over stackalloc or a bool[], as CoreLib's SearchValues.TryGetSingleRange marks values it
// has seen (#273). bool[] is stored as bytes, so these are byte spans: native views for stackalloc,
// managed views over the array.
public static unsafe class Probe
{
    private static int Mark(int range, int first, int second)
    {
        Span<bool> seen = range <= 8 ? stackalloc bool[8] : new bool[range];
        seen[first] = true;
        seen[second] = true;
        int marked = 0;
        for (int i = 0; i < range; i++) if (seen[i]) marked = marked * 100 + i + 1;
        return marked;
    }

    public static int Stack() => Mark(6, 4, 1);

    public static int Array() => Mark(40, 33, 2);

    public static int FromArray()
    {
        bool[] flags = new bool[3];
        Span<bool> view = flags;
        view[2] = true;
        return (flags[2] ? 10 : 0) + (flags[0] ? 1 : 0) + view.Length * 100;
    }

    public static int ReadOnly()
    {
        ReadOnlySpan<bool> view = new[] { false, true, true };
        int count = 0;
        foreach (bool flag in view) if (flag) count++;
        return count;
    }

    public static int OutOfRange()
    {
        Span<bool> seen = new bool[2];
        try { seen[2] = true; return 0; } catch (IndexOutOfRangeException) { return 1; }
    }
}
