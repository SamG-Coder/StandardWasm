using System;
using System.Runtime.InteropServices;

namespace IcuInputPins
{
    // Stage 466 (#273, decision 0112): spans pinned with fixed (char* p = &MemoryMarshal.GetReference(span))
    // and passed directly to System.Globalization.Native's const UChar* inputs, as CoreLib's
    // CompareInfo.IcuStartsWith does. The same code runs on the Windows x86 CLR (Pal bound to CoreLib's
    // Interop.Globalization, Windows' ICU) and in Edge (the DllImports, the ICU sidecar). Results pack
    // three-digit fields into one long.
    public static unsafe partial class Cases
    {
        private const int None = 0, IgnoreCase = 1;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        private static int Starts(IntPtr h, ReadOnlySpan<char> source, ReadOnlySpan<char> prefix, int options)
        {
            int match = -1;
            fixed (char* pSource = &MemoryMarshal.GetReference(source))
            fixed (char* pPrefix = &MemoryMarshal.GetReference(prefix))
            {
                int found = Pal.StartsWith(h, pPrefix, prefix.Length, pSource, source.Length, options, &match);
                return found * 10 + (found != 0 ? match : 0);
            }
        }

        private static int Ends(IntPtr h, ReadOnlySpan<char> source, ReadOnlySpan<char> suffix, int options)
        {
            int match = -1;
            fixed (char* pSource = &MemoryMarshal.GetReference(source))
            fixed (char* pSuffix = &MemoryMarshal.GetReference(suffix))
            {
                int found = Pal.EndsWith(h, pSuffix, suffix.Length, pSource, source.Length, options, &match);
                return found * 10 + (found != 0 ? match : 0);
            }
        }

        // One call per helper: a pinned pointer passed to an ICU input has exactly one use (decision 0112).
        private static int Find(IntPtr h, ReadOnlySpan<char> source, ReadOnlySpan<char> target)
        {
            int match = -1;
            fixed (char* pSource = &MemoryMarshal.GetReference(source))
            fixed (char* pTarget = &MemoryMarshal.GetReference(target))
                return Pal.IndexOf(h, pTarget, target.Length, pSource, source.Length, None, &match);
        }

        private static int FindLast(IntPtr h, ReadOnlySpan<char> source, ReadOnlySpan<char> target)
        {
            int match = -1;
            fixed (char* pSource = &MemoryMarshal.GetReference(source))
            fixed (char* pTarget = &MemoryMarshal.GetReference(target))
                return Pal.LastIndexOf(h, pTarget, target.Length, pSource, source.Length, None, &match);
        }

        private static int Compare(IntPtr h, ReadOnlySpan<char> left, ReadOnlySpan<char> right, int options)
        {
            fixed (char* pLeft = &MemoryMarshal.GetReference(left))
            fixed (char* pRight = &MemoryMarshal.GetReference(right))
            {
                int result = Pal.CompareString(h, pLeft, left.Length, pRight, right.Length, options);
                return result < 0 ? 1 : result > 0 ? 2 : 0;
            }
        }

        public static long Prefixes()
        {
            IntPtr h = Pal.SortHandle("en-US");
            return Pack(Pack(Pack(Pack(0, Starts(h, "Hello World", "Hello", None)), Starts(h, "Hello World", "hello", IgnoreCase)),
                Starts(h, "Hello World", "World", None)), Starts(h, "Hello", "", None));
        }

        public static long Suffixes()
        {
            IntPtr h = Pal.SortHandle("en-US");
            return Pack(Pack(Pack(0, Ends(h, "Hello World", "World", None)), Ends(h, "Hello World", "WORLD", IgnoreCase)),
                Ends(h, "".AsSpan(), "x", None));
        }

        public static long Searches()
        {
            IntPtr h = Pal.SortHandle("en-US");
            ReadOnlySpan<char> text = "abcabc";
            return Pack(Pack(Pack(0, Find(h, text, "bc")), FindLast(h, text, "bc")), Find(h, text, "zz") + 50);
        }

        public static long Comparisons()
        {
            IntPtr h = Pal.SortHandle("en-US");
            return Pack(Pack(Pack(0, Compare(h, "apple", "Banana", None)), Compare(h, "Banana", "banana", IgnoreCase)),
                Compare(h, "", "a", None));
        }

        // A slice that starts inside its string and a stackalloc (native) view.
        public static long Views()
        {
            IntPtr h = Pal.SortHandle("en-US");
            Span<char> native = stackalloc char[5];
            native[0] = 'H'; native[1] = 'e'; native[2] = 'l'; native[3] = 'l'; native[4] = 'o';
            return Pack(Pack(Pack(0, Starts(h, "xxHello".AsSpan(2), "Hell", None)), Starts(h, native, "He", None)),
                Ends(h, "say hello", native, IgnoreCase));
        }

        // NlsCompareString's shape: the locale name and both spans pinned, passed straight to
        // kernel32!CompareStringEx. Windows answers it; the browser host does not register the entry, so Edge
        // reports a located EntryPointNotFoundException (a recorded difference in verify.mjs).
        private static int NlsCompare(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
        {
            fixed (char* name = "en-US")
            fixed (char* pLeft = &MemoryMarshal.GetReference(left))
            fixed (char* pRight = &MemoryMarshal.GetReference(right))
                return Pal.CompareStringEx(name, 0, pLeft, left.Length, pRight, right.Length, null, null, (IntPtr)0);
        }

        // The pins live in NlsCompare, which has no exception clauses (decision 0112 skips methods that do).
        public static long NlsShape()
        {
            try { return Pack(0, NlsCompare("apple", "Banana")); }
            catch (EntryPointNotFoundException) { return Pack(0, 799); }
        }
    }
}
