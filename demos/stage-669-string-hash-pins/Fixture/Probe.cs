using System.Collections.Generic;

namespace StringHashPins
{
    // Dictionary<string, string> with the default comparer hashes keys with CoreLib's
    // String.GetNonRandomizedHashCode: fixed (char* src = &_firstChar), read as uint words two units at a time,
    // with the terminating '\0' completing an odd length. Decision 0112's read-only string pin now covers it
    // (Stage 669): the `ldflda _firstChar` pin source, seed stores between the pin and its pointer, and
    // `ptr += 2`.
    public static class Probe
    {
        private static readonly string[] Letters = { "a", "b", "c", "d", "e", "f", "g", "h", "i" };
        private static readonly string[] Keys = { "", "a", "ab", "abc", "abcd", "abcde", "abcdef", "abcdefg", "abcdefgh", "abcdefghi" };

        // Each key maps to the next key (values are compared by identity, so no formatting is involved).
        private static Dictionary<string, string> Build()
        {
            var map = new Dictionary<string, string>();
            for (int i = 0; i < Keys.Length; i++) map[Keys[i]] = Keys[(i + 1) % Keys.Length];
            return map;
        }

        // Every length from 0 to 9 (both parities, the loop and the tail word) is found again.
        public static int FindsEveryLength()
        {
            var map = Build();
            int found = 0;
            for (int i = 0; i < Keys.Length; i++)
                if (ReferenceEquals(map[Keys[i]], Keys[(i + 1) % Keys.Length])) found |= 1 << i;
            return found;
        }

        // Keys built at run time hash the same as the literals.
        public static int FreshKeys()
        {
            var map = Build();
            int found = 0;
            for (int i = 0; i < Keys.Length; i++)
            {
                // A concatenation allocates a new string with the same units as the literal key.
                string fresh = i == 0 ? string.Empty : Keys[i - 1] + Letters[i - 1];
                if (map.ContainsKey(fresh) && ReferenceEquals(map[fresh], Keys[(i + 1) % Keys.Length])) found |= 1 << i;
            }
            return found;
        }

        // Missing keys, including prefixes and keys that differ only in the last unit.
        public static int MissingKeys()
        {
            var map = Build();
            int missing = 0;
            string[] probes = { "abcdefghij", "abd", "b", "abcdefgi", "ABC" };
            for (int i = 0; i < probes.Length; i++)
                if (!map.ContainsKey(probes[i])) missing |= 1 << i;
            return missing;
        }

        public static int All() => FindsEveryLength() * 4096 * 32 + FreshKeys() * 32 + MissingKeys();
    }
}
