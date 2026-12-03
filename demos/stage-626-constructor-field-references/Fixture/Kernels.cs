namespace ConstructorFieldReferences
{
    // CoreLib's System.Buffers.ProbabilisticMap shape: a readonly struct whose constructor takes a ref to its own first
    // field and writes the map through it.
    public readonly struct CharacterMap
    {
        private readonly uint _e0, _e1, _e2, _e3, _e4, _e5, _e6, _e7;

        public CharacterMap(string values)
        {
            _e0 = _e1 = _e2 = _e3 = _e4 = _e5 = _e6 = _e7 = 0;
            ref uint charMap = ref _e0;
            foreach (char c in values)
                System.Runtime.CompilerServices.Unsafe.Add(ref charMap, c & 7) |= 1u << (c >> 3 & 31);
        }

        public uint First => _e0;
    }

    // The same map written through its fields directly, which compiles.
    public readonly struct DirectMap
    {
        private readonly uint _e0, _e1;

        public DirectMap(string values)
        {
            uint low = 0, high = 0;
            foreach (char c in values)
                if ((c & 1) == 0) low |= 1u << (c & 31); else high |= 1u << (c & 31);
            _e0 = low;
            _e1 = high;
        }

        public int Sum => (int)(_e0 ^ _e1 >> 1);
    }

    public static class Kernels
    {
        public static int DirectFields() => new DirectMap("aeiou").Sum;
        public static int RejectOwnFieldReference() => (int)new CharacterMap("aeiou").First;
        public static int RejectEmptyMap() => (int)new CharacterMap("").First;
    }
}
