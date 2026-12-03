namespace StringHashCodes
{
    // String.GetHashCode hashes the UTF-16 bytes with Marvin and a per-process random seed. The
    // Hash* kernels return raw hashes, which the oracle recomputes with CoreLib's Marvin under the
    // test host's deterministic seed; the others only compare hashes.
    public static class Kernels
    {
        public static int HashEmpty() => "".GetHashCode();

        public static int HashOdd() => "abcde".GetHashCode();

        public static int HashEven() => "abcd".GetHashCode();

        public static int HashLong() => "The quick brown fox jumps over the lazy dog.".GetHashCode();

        public static int HashNonAscii() => "été 中文 😀".GetHashCode();

        public static int EqualStrings()
        {
            string built = string.Concat("abc", "de");
            return "abcde".GetHashCode() == built.GetHashCode() ? 1 : 0;
        }

        public static int DifferentStrings() => "abcde".GetHashCode() == "abcdf".GetHashCode() ? 0 : 1;
    }
}
