namespace PeLibrary
{
    internal static class SimdValueStorage
    {
        // A distinct CLI value identity with no managed object layout.
        // 0x95 on the Mono line; 0x96 once merged with main, where 0x95 is ReadOnlyInt16Span.
        internal const int Vector128Word = 0x96;
    }
}
