using System;

namespace IcuGlobalizationFixture
{
    // Stage 413 (#206, lane E of #329, decision 0123): en-US culture data, collation, casing,
    // normalization and IDNA through CoreCLR's System.Globalization.Native entries. The same case code is
    // compiled twice. In the fixture (Wasm), Pal's methods are the DllImports CoreLib declares, which the
    // launch answers from the ICU sidecar. In the oracle (Windows x86 CLR), Pal calls CoreLib's own
    // internal Interop.Globalization methods, which reach Windows' ICU. Each case packs up to six fields
    // of -100..899 into one long (see Pack); text and keys compare through FNV-1a hashes folded to 0..799.
    public static unsafe partial class Cases
    {
        private const uint EnglishDisplayName = 0x72, NativeDisplayName = 0x73, DecimalSeparator = 0xe, ThousandSeparator = 0xf,
            Iso4217 = 0x15, NativeLanguageName = 0x4, EnglishLanguageName = 0x1001, EnglishCountryName = 0x1002,
            LocalizedCountryName = 0x6, AMDesignator = 0x28, PMDesignator = 0x29, NegativeSign = 0x51,
            FirstDayOfWeek = 0x100c, MeasurementSystem = 0xd, LanguageId = 0x1,
            NegativeNumberFormat = 0x1010, GroupingDigit = 0x10;
        private const int IgnoreCase = 1, None = 0, NormalizationC = 1, NormalizationD = 2;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        private static int Hash(char* text, int units)
        {
            uint hash = 2166136261;
            for (int i = 0; i < units; i++) hash = (hash ^ text[i]) * 16777619;
            return (int)(hash % 800);
        }

        private static int HashBytes(byte* bytes, int count)
        {
            uint hash = 2166136261;
            for (int i = 0; i < count; i++) hash = (hash ^ bytes[i]) * 16777619;
            return (int)(hash % 800);
        }

        private static int Length(char* text) { int n = 0; while (text[n] != '\0') n++; return n; }

        // The en-US locale name ICU canonicalizes to.
        public static long LocaleName()
        {
            char* value = stackalloc char[100];
            int ok;
            fixed (char* name = "en-US") ok = Pal.GetLocaleName((ushort*)name, value, 100);
            int length = ok != 0 ? Length(value) : 0;
            return Pack(Pack(Pack(0, ok), length), Hash(value, length));
        }

        // String data hashed field by field: up to six LocaleStringData values of en-US.
        private static long Strings(uint[] types)
        {
            char* value = stackalloc char[100];
            long packed = 0;
            for (int i = 0; i < types.Length; i++)
            {
                int ok;
                fixed (char* name = "en-US") ok = Pal.GetLocaleInfoString((ushort*)name, types[i], value, 100, null);
                packed = Pack(packed, ok != 0 ? Hash(value, Length(value)) : 799);
            }
            return packed;
        }

        // Separators, currency code, AM and PM designators and negative sign.
        public static long LocaleStrings() =>
            Strings(new[] { DecimalSeparator, ThousandSeparator, Iso4217, AMDesignator, PMDesignator, NegativeSign });

        // Display names: the browser-wasm ICU data has no display-name tables (#392), so the runner records
        // these three cases as located profile differences, never as matches.
        public static long DisplayNames() => Strings(new[] { EnglishDisplayName, NativeDisplayName });
        public static long LanguageNames() => Strings(new[] { NativeLanguageName, EnglishLanguageName });
        public static long CountryNames() => Strings(new[] { EnglishCountryName, LocalizedCountryName });

        // Integer data: first day of week, measurement system, language id (folded), negative number
        // format, grouping sizes.
        public static long LocaleNumbers()
        {
            int* value = stackalloc int[2];
            long packed = 0;
            uint[] types = { FirstDayOfWeek, MeasurementSystem, NegativeNumberFormat };
            fixed (char* name = "en-US")
            {
                for (int i = 0; i < types.Length; i++)
                {
                    *value = -1;
                    int ok = Pal.GetLocaleInfoInt((ushort*)name, types[i], value);
                    packed = Pack(packed, ok != 0 ? *value : 799);
                }
                *value = -1;
                Pal.GetLocaleInfoInt((ushort*)name, LanguageId, value);
                packed = Pack(packed, *value % 800);
                value[0] = -1; value[1] = -1;
                int grouping = Pal.GetLocaleInfoGroupingSizes((ushort*)name, GroupingDigit, value, value + 1);
                packed = Pack(packed, grouping * 100 + value[0] * 10 + value[1]);
            }
            return packed;
        }

        // Collation under the en-US sort handle: ordinal-insensitive comparisons, prefix and index
        // matches with their match lengths, and the sort key of a word.
        public static long Collation()
        {
            IntPtr handle = Pal.SortHandle("en-US");
            int* match = stackalloc int[1];
            long packed = 0;
            fixed (char* apple = "apple")
            fixed (char* banana = "Banana")
            fixed (char* upper = "APPLE")
            fixed (char* text = "Hello World")
            fixed (char* world = "WORLD")
            {
                packed = Pack(packed, Pal.CompareString(handle, apple, 5, banana, 6, None) + 1);
                packed = Pack(packed, Pal.CompareString(handle, apple, 5, upper, 5, IgnoreCase) + 1);
                packed = Pack(packed, Pal.CompareString(handle, apple, 5, upper, 5, None) + 1);
                *match = -1;
                int index = Pal.IndexOf(handle, world, 5, text, 11, IgnoreCase, match);
                packed = Pack(packed, index * 10 + *match);
                *match = -1;
                int starts = Pal.StartsWith(handle, apple, 3, apple, 5, None, match);
                packed = Pack(packed, starts * 10 + *match);
                byte* key = stackalloc byte[64];
                int keyLength = Pal.GetSortKey(handle, apple, 5, key, 64, None);
                packed = Pack(packed, keyLength > 0 ? HashBytes(key, keyLength) : 799);
            }
            Pal.CloseSortHandle(handle);
            return packed;
        }

        // Casing: culture, invariant and Turkish upper and lower casing of "istanbul İı".
        public static long Casing()
        {
            char* output = stackalloc char[16];
            long packed = 0;
            fixed (char* text = "istanbul İı")
            {
                Pal.ChangeCase(text, 11, output, 11, 1); packed = Pack(packed, Hash(output, 11));
                Pal.ChangeCase(text, 11, output, 11, 0); packed = Pack(packed, Hash(output, 11));
                Pal.ChangeCaseInvariant(text, 11, output, 11, 1); packed = Pack(packed, Hash(output, 11));
                Pal.ChangeCaseTurkish(text, 11, output, 11, 1); packed = Pack(packed, Hash(output, 11));
                Pal.ChangeCaseTurkish(text, 11, output, 11, 0); packed = Pack(packed, Hash(output, 11));
            }
            return packed;
        }

        // Normalization of a precomposed and a decomposed e-acute, and the IDNA ASCII form of a name.
        public static long NormalizationAndIdna()
        {
            char* output = stackalloc char[64];
            long packed = 0;
            fixed (char* composed = "café")
            fixed (char* decomposed = "café")
            fixed (char* host = "bücher.example")
            {
                int d = Pal.NormalizeString(NormalizationD, composed, 4, output, 64);
                packed = Pack(packed, d);
                packed = Pack(packed, d > 0 ? Hash(output, d) : 799);
                int c = Pal.NormalizeString(NormalizationC, decomposed, 5, output, 64);
                packed = Pack(packed, c);
                packed = Pack(packed, Pal.IsNormalized(NormalizationC, decomposed, 5));
                int ascii = Pal.ToAscii(0, host, 14, output, 64);
                packed = Pack(packed, ascii);
                packed = Pack(packed, ascii > 0 ? Hash(output, ascii) : 799);
            }
            return packed;
        }
    }
}
