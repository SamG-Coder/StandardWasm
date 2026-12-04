using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (G1b): CoreLib's UTF8EncodingSealed.GetBytesForSmallInput stackallocs a byte buffer and wraps it with
    // `new Span<byte>(ref *pDestination, bytesWritten)`: the internal Span<T>(ref T, int) constructor receives an
    // unmanaged pointer where a byref is expected (valid, unverifiable IL). The span then views native memory, exactly
    // the view Span<T>(void*, int) builds, so the constructor lowers to that native view (NativeByteSpan,
    // NativeCharacterSpan or NativeInt32Span).
    //
    // The pointer must be a native-pointer local loaded by the record just before the length's single push, and
    // both must be reached only by fallthrough, so no other path can supply a managed location in its place. The
    // internal constructor does not validate its length (the CLR only asserts it); the native view's length is what
    // the caller computed, as on the CLR. Any other byref argument stays LocationAsSpan.
    internal static class NativeLocationSpans
    {
        // The native span kind for `slot`'s newobj Span<T>(ref T, int) of `spanType`, or 0. operand[0] receives the
        // read-only view flag (1 for ReadOnlySpan<byte> and ReadOnlySpan<char>).
        internal static int Kind(int[] records, int[] clauses, int[] frame, int slot, int spanType, int[] operand)
        {
            int kind = spanType == WritableByteSpan || spanType == ReadOnlyByteSpan ? NativeByteSpan :
                spanType == WritableCharacterSpan || spanType == CharacterSpan ? NativeCharacterSpan :
                spanType == WritableInt32Span ? NativeInt32Span : 0;
            if (kind == 0) return 0;
            int length = RecordWalk.OnlyFallthroughPredecessor(records, clauses, slot);
            if (length < 0 || records[length] != Load && records[length] != Constant) return 0;
            int pointer = RecordWalk.OnlyFallthroughPredecessor(records, clauses, length);
            if (pointer < 0 || records[pointer] != Load) return 0;
            int local = records[pointer + 1];
            if (local < 0 || local >= frame.Length || !IsNativeInteger(frame[local])) return 0;
            operand[0] = spanType == ReadOnlyByteSpan || spanType == CharacterSpan ? 1 : 0;
            return kind;
        }
    }
}
