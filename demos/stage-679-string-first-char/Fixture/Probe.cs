using System;
using System.Runtime.InteropServices;

namespace StringFirstChar
{
    // CoreLib's String.GetRawStringData() and GetPinnableReference() are `ldarg.0; ldflda _firstChar; ret`
    // (#502, Stage 679): a reference to the string's own first unit. CoreLib reaches them from many string
    // operations; a trapping build must compile both (no trap), and these operations must match the CLR in Edge.
    public static class Probe
    {
        private static int Hash(string text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        public static int SpanReference() => MemoryMarshal.GetReference("xyz".AsSpan());
        public static int Concatenated() => Hash(string.Concat("ab", "cd", "ef"));
        public static int Replaced() => Hash("a-b-c".Replace('-', '+'));
        public static int UpperInvariant() => Hash("Hello World".ToUpperInvariant());
        public static int Found() => "find the needle".IndexOf('n') * 100 + "abc".IndexOf('z');
        public static int Substrings() => Hash("prefix:value".Substring(7));

        // Replaced, UpperInvariant and Found are in the oracle but not in All: in Edge they reach a located trap in
        // CoreLib's generic Unsafe.Add (MethodDef 33651) on their vectorized paths, which is another lane's site.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { SpanReference(), Concatenated(), Substrings() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
