using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // #232 intrinsic audit: CoreLib's estimate intrinsics have self-call placeholder bodies (IntrinsicPlaceholders)
    // that the JIT always replaces. Their contract allows any result within the hardware estimate's error, and the
    // exact value is the JIT's own fallback when the CPU has no estimate instruction:
    //
    //   Math.ReciprocalEstimate(double), MathF.ReciprocalEstimate(float)          1 / x
    //   Math.ReciprocalSqrtEstimate(double), MathF.ReciprocalSqrtEstimate(float)  1 / sqrt(x)
    //   double.MultiplyAddEstimate(a, b, c), float.MultiplyAddEstimate(a, b, c)  a * b + c, unfused (the contract
    //                                                                             leaves fusing to the platform)
    //
    // Each is a leaf Wasm body over its parameters. Every other placeholder stays IntrinsicPlaceholders' located -2.
    internal static class IntrinsicEstimates
    {
        internal const int None = 0, Reciprocal = 1, ReciprocalSqrt = 2, MultiplyAdd = 3, Single = 4;

        // The estimate `row` implements (plus Single for the float forms), or None.
        internal static int Identify(byte[] image, int[] layout, int[] heaps, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return None; // static only
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int kind = MatchesAscii(image, heaps, name, "ReciprocalEstimate") ? Reciprocal :
                MatchesAscii(image, heaps, name, "ReciprocalSqrtEstimate") ? ReciprocalSqrt :
                MatchesAscii(image, heaps, name, "MultiplyAddEstimate") ? MultiplyAdd : None;
            if (kind == None) return None;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            int parameters = kind == MultiplyAdd ? 3 : 1;
            // Blob: length, DEFAULT, parameter count, the return type and each parameter all R8 (0x0D) or all R4 (0x0C).
            if (blob < 1 || blob + 3 + parameters >= heaps[1]) return None;
            int at = heaps[0] + blob;
            if (image[at] != 3 + parameters || image[at + 1] != 0 || image[at + 2] != parameters) return None;
            byte element = image[at + 3];
            if (element != 0x0d && element != 0x0c) return None;
            for (int i = 1; i <= parameters; i++)
                if (image[at + 3 + i] != element) return None;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return None;
            int declaring = ObjectLayouts.Owner(image, heaps, layout, row, false);
            bool single = element == 0x0c;
            string type = kind == MultiplyAdd ? single ? "Single" : "Double" : single ? "MathF" : "Math";
            return declaring > 0 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, declaring, "System", type)
                ? kind | (single ? Single : 0) : None;
        }

        // The function body (no size prefix): no locals, the expression over parameters 0..2, end.
        internal static int WriteBody(byte[] code, int used, int estimate)
        {
            bool single = (estimate & Single) != 0;
            int kind = estimate & ~Single;
            code[used++] = 0; // no additional locals
            if (kind == MultiplyAdd)
            {
                code[used++] = 0x20; code[used++] = 0; // local.get a
                code[used++] = 0x20; code[used++] = 1; // local.get b
                code[used++] = single ? (byte)0x94 : (byte)0xa2; // mul
                code[used++] = 0x20; code[used++] = 2; // local.get c
                code[used++] = single ? (byte)0x92 : (byte)0xa0; // add
            }
            else
            {
                if (single)
                {
                    code[used++] = 0x43; // f32.const 1.0
                    code[used++] = 0x00; code[used++] = 0x00; code[used++] = 0x80; code[used++] = 0x3f;
                }
                else
                {
                    code[used++] = 0x44; // f64.const 1.0
                    for (int i = 0; i < 6; i++) code[used++] = 0;
                    code[used++] = 0xf0; code[used++] = 0x3f;
                }
                code[used++] = 0x20; code[used++] = 0; // local.get x
                if (kind == ReciprocalSqrt) code[used++] = single ? (byte)0x91 : (byte)0x9f; // sqrt
                code[used++] = single ? (byte)0x95 : (byte)0xa3; // div
            }
            code[used++] = 0x0b;
            return used;
        }
    }
}
