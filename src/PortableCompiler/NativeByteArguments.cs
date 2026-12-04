using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (G1b, Stage 678): CoreLib passes unmanaged pointers straight to writable `ref byte` parameters: Utf8Utility.
    // TranscodeToUtf8 hands its `byte* pOutputBuffer` to WriteTwoUtf16CharsAsTwoUtf8ThreeByteSequences(ref byte, uint),
    // and Ascii.NarrowUtf16ToAscii passes `pAsciiBuffer + i` to NarrowTwoUtf16CharsToAsciiAndWriteToBuffer. That is valid,
    // unverifiable IL. A byte location with a null owner is exactly such a native address (the native-view form #273
    // gave byte locations), so the verifier accepts a native integer for a WritableByteLocation parameter and the call
    // passes (null, address). Address 0 then throws NullReferenceException at its first use, as the CLR's would.
    //
    // Locations with a null owner need the native-view emission in every function that may receive one, so a call to a
    // method with a WritableByteLocation parameter turns native views on for the module. Read-only `ref byte`
    // parameters (StaticByteLocation) keep the verifier's PointerByrefMix -2 for a native argument.
    internal static class NativeByteArguments
    {
        // `ref int` parameters are common (`out int`), so for those the caller must also hold a native pointer in a local or
        // parameter, as Control.WmWindowPosChanging's WINDOWPOS* does when it passes `&pos->x` (#232 G1b), or allocate
        // with localloc, whose address a Release build may keep on the stack only (`localloc; dup; call Bump(ref int)`).
        internal static void Bind(int[] signatures, int signature, int arity, long[] hostUse, int[] frame, int slots, int[] records)
        {
            bool nativeFrame = false;
            for (int i = 0; i < slots && i < frame.Length; i++) nativeFrame |= IsNativeInteger(frame[i]);
            for (int slot = 0; !nativeFrame && slot < records.Length; slot += BranchIl.Width)
                nativeFrame = records[slot] == BranchIl.LocalAllocate;
            for (int argument = 0; argument < arity; argument++)
            {
                int parameter = signatures[signature + 1 + argument];
                if (parameter == WritableByteLocation || parameter == Int32Location && nativeFrame)
                {
                    hostUse[0] = hostUse[0] | WasmImports.NativeCharacterViews;
                    return;
                }
            }
        }
    }
}
