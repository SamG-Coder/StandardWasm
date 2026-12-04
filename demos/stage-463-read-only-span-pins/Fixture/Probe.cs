using System;
using System.Runtime.InteropServices;

namespace ReadOnlySpanPins;

// fixed (char* p = &MemoryMarshal.GetReference(span)) with reads only, as CoreLib's
// Number.NumberToStringFormat pins its format (decision 0112, #273).
public static unsafe class Probe
{
    // The three read shapes NumberToStringFormat uses: p[i], p[i++] and p[i + 1].
    private static int Scan(ReadOnlySpan<char> text)
    {
        int hash = text.Length, i = 0;
        fixed (char* p = &MemoryMarshal.GetReference(text))
        {
            while (i < text.Length - 1)
            {
                hash = hash * 31 + p[i];
                hash = hash * 31 + p[i + 1];
                hash = hash * 31 + p[i++];
            }
            if (i < text.Length) hash = hash * 31 + p[i];
        }
        return hash;
    }

    public static int StringView() => Scan("#,##0.00;(#)");

    // A view that starts inside its owner: the copy must begin at the view's offset.
    public static int StringSlice() => Scan("xabcy".AsSpan(1, 3));

    public static int StackView()
    {
        Span<char> buffer = stackalloc char[3];
        buffer[0] = 'n'; buffer[1] = 'a'; buffer[2] = 't';
        return Scan(buffer);
    }

    // A second fixed block reuses the same pinned slot, as in NumberToStringFormat.
    public static int TwoBlocks()
    {
        ReadOnlySpan<char> text = "pin";
        int total = 0;
        fixed (char* p = &MemoryMarshal.GetReference(text)) total += p[0];
        fixed (char* q = &MemoryMarshal.GetReference(text)) total += q[2] * 1000;
        return total;
    }

    // A default view pins to address 0 and an empty view to a non-null block; neither is read.
    public static int DefaultSpan() => Scan(default);

    public static int EmptyString() => Scan("");

    // A write through the pointer is not read-only: the read-only pin doesn't apply, and Stage 830's copy-pin with
    // write-back (a writable Span<char>) does.
    public static int WritesThrough()
    {
        Span<char> text = new[] { 'a', 'b' };
        fixed (char* p = &MemoryMarshal.GetReference(text)) p[0] = 'z';
        return text[0];
    }
}
