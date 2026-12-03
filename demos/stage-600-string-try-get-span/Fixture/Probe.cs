using System;
using System.Globalization;

namespace StringTryGetSpan
{
    // Stage 600 (#329, swarm G1): public string searches whose CoreLib bodies take a slice with the
    // internal `bool String.TryGetSpan(int startIndex, int count, out ReadOnlySpan<char> slice)`.
    // TryGetSpan succeeds when (ulong)(uint)startIndex + (uint)count <= (uint)Length; otherwise the
    // caller throws ArgumentOutOfRangeException. Every probe returns an int so the CLR and Wasm agree on it.
    public static class Probe
    {
        private const string Text = "standard wasm, standard slices";

        // Ordinal.IndexOf: a match inside the window, reported from the start of the string.
        public static int OrdinalFound() => Text.IndexOf("standard", 3, 20, StringComparison.Ordinal);

        // The match starts inside the window but ends after it.
        public static int OrdinalOutsideWindow() => Text.IndexOf("slices", 15, 14, StringComparison.Ordinal);

        // An empty window at the end of the string: start == Length, count == 0 is a valid slice.
        public static int OrdinalEmptyWindow() => Text.IndexOf("", Text.Length, 0, StringComparison.Ordinal);

        // start + count one past the end: TryGetSpan fails and the caller throws.
        public static int OrdinalPastEnd() => Thrown(() => Text.IndexOf("s", 10, Text.Length - 9, StringComparison.Ordinal));

        // A negative count is a huge unsigned count: the 64-bit sum still exceeds Length.
        public static int OrdinalNegativeCount() => Thrown(() => Text.IndexOf("s", 1, -1, StringComparison.Ordinal));

        // int.MaxValue + int.MaxValue wraps in 32 bits but not in TryGetSpan's 64-bit check.
        public static int OrdinalWrappingRange() => Thrown(() => Text.IndexOf("s", int.MaxValue, int.MaxValue, StringComparison.Ordinal));

        // CompareInfo.IndexOf(string, string, int, int, CompareOptions) slices the source the same way.
        public static int CompareInfoIndexOf() =>
            CultureInfo.InvariantCulture.CompareInfo.IndexOf(Text, "wasm", 2, 20, CompareOptions.Ordinal);

        public static int CompareInfoIndexOfPastEnd() =>
            Thrown(() => CultureInfo.InvariantCulture.CompareInfo.IndexOf(Text, "wasm", 25, 6, CompareOptions.Ordinal));

        // CompareInfo.Compare(string, int, int, string, int, int, CompareOptions) slices both strings.
        public static int CompareInfoCompare() => Math.Sign(
            CultureInfo.InvariantCulture.CompareInfo.Compare(Text, 0, 8, Text, 15, 8, CompareOptions.Ordinal));

        public static int CompareInfoCompareLess() => Math.Sign(
            CultureInfo.InvariantCulture.CompareInfo.Compare(Text, 9, 4, Text, 24, 6, CompareOptions.Ordinal));

        public static int CompareInfoComparePastEnd() =>
            Thrown(() => CultureInfo.InvariantCulture.CompareInfo.Compare(Text, 0, 4, Text, 28, 4, CompareOptions.Ordinal));

        // 1: ArgumentOutOfRangeException, 2: another exception, 0: none (the result is then ignored).
        private static int Thrown(Func<int> search)
        {
            try { search(); return 0; }
            catch (ArgumentOutOfRangeException) { return 1; }
            catch (Exception) { return 2; }
        }
    }
}
