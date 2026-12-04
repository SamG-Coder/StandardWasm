using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // #232 audit: CoreLib marks methods the JIT always expands with [Intrinsic]
    // (System.Runtime.CompilerServices.IntrinsicAttribute). Some have no usable IL fallback. Their body either
    //
    //   - never returns: it only throws (RuntimeHelpers.IsBitwiseEquatable<T>, Unsafe's placeholders, StubHelpers,
    //     AsyncHelpers.AsyncSuspend), or
    //   - calls itself with its own instantiation on some path (double.ConvertToIntegerNative<TInteger> for a
    //     primitive TInteger), recursing forever there. A body that only forwards its arguments to itself
    //     (Math.ReciprocalEstimate, Interlocked.Exchange, the barriers) is left to the body lowerings and then to
    //     SelfCallPlaceholders (Stage 478), which already locates it or makes a barrier an exact no-op.
    //
    // The CLR never runs either body. A call that no lowering in this compiler replaced reaches one, so compiling it
    // would turn the CLR's result into an exception or a stack overflow with no diagnostic. Find names such a body;
    // the compiler then fails it with a located -2 (a trap in a trapping build) at the throwing body's IL 0, or at
    // the self call. Virtual methods are excluded: Type.IsByRefLike, Type.GetGenericTypeDefinition and
    // Type.TypeHandle really throw NotSupportedException for a Type subclass, and the JIT folds only typeof() uses.
    internal static class IntrinsicPlaceholders
    {
        // The IL offset at which `row`'s body is a placeholder, or -1 when it is an ordinary body.
        internal static int Find(byte[] image, int[] layout, int[] heaps, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x40) != 0) return -1; // virtual
            var body = new int[6];
            if (MethodBodies.Read(image, (uint)MethodDefinitions.ReadColumn(image, layout, row, 0), body) != 0) return -1;
            int offset = Placeholder(image, layout, heaps, row, body[0], body[1]);
            if (offset < 0) return -1;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !IsIntrinsic(image, layout, heaps, counts, first, row)) return -1;
            return offset;
        }

        // Decision 0105 amendment: whether `row` is a CoreLib [Intrinsic] method whose IL does not state its meaning (no
        // `ret`, or any call to itself, forwarding ones included). PinnedArrays' alias proof then judges it by signature.
        internal static bool IsPlaceholderBody(byte[] image, int[] layout, int[] heaps, int row)
        {
            var body = new int[6];
            if (MethodBodies.Read(image, (uint)MethodDefinitions.ReadColumn(image, layout, row, 0), body) != 0) return false;
            if (Placeholder(image, layout, heaps, row, body[0], body[1], true) < 0) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                IsIntrinsic(image, layout, heaps, counts, first, row);
        }

        // 0 for a body without `ret`; the offset of a call to `row` itself with its own instantiation; else -1.
        private static int Placeholder(byte[] image, int[] layout, int[] heaps, int row, int start, int length, bool forwards = false)
        {
            bool returns = false;
            int self = -1;
            var counts = new int[45];
            var spec = new int[MethodSpecifications.Width];
            for (int pc = 0; pc < length;)
            {
                int at = pc, op = image[start + pc++], size;
                if (op == 0xfe)
                {
                    if (pc >= length) return -1;
                    size = PinnedArrays.ExtendedOperand(image[start + pc++]);
                }
                else if (op == 0x45)
                {
                    if (length - pc < 4) return -1;
                    size = 4 + 4 * (int)U32(image, (uint)(start + pc));
                }
                else size = PinnedArrays.Operand(op);
                if (size < 0 || length - pc < size) return -1;
                if (op == 0x2a) returns = true;
                if ((op == 0x28 || op == 0x6f) && self < 0)
                {
                    uint token = U32(image, (uint)(start + pc));
                    if (token == (0x06000000u | (uint)row)) self = at;
                    else if (token >> 24 == 0x2b)
                    {
                        if (counts[6] == 0 && MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
                        if (MethodSpecifications.Read(image, heaps, layout, counts, (int)(token & 0xffffff), spec) >= 0 &&
                            spec[MethodSpecifications.Target] == row << 1 && OwnInstantiation(image, spec))
                            self = at;
                    }
                }
                pc += size;
            }
            if (!returns) return 0;
            // `ldarg 0..n-1; call self; ret` exactly is SelfCallPlaceholders' shape: body lowerings (Interlocked's
            // exchanges) replace it first, and that pass makes the barriers and GC poll exact no-ops after them.
            return self < 0 || !forwards && ForwardsOnly(image, start, length, self) ? -1 : self;
        }

        // The body is only argument loads, the call at `call`, and ret.
        private static bool ForwardsOnly(byte[] image, int start, int length, int call)
        {
            if (call + 6 != length || image[start + call + 5] != 0x2a) return false;
            for (int pc = 0; pc < call; pc++)
            {
                int op = image[start + pc];
                if (op == 0x0e) pc++; // ldarg.s
                else if (op < 0x02 || op > 0x05) return false;
            }
            return true;
        }

        // The instantiation is !!0, !!1, ... in order: the generic method's own parameters.
        private static bool OwnInstantiation(byte[] image, int[] spec)
        {
            int at = spec[MethodSpecifications.Arguments], arity = spec[MethodSpecifications.Arity];
            if (arity > 127 || spec[MethodSpecifications.End] - at != 2 * arity) return false;
            for (int i = 0; i < arity; i++)
                if (image[at + 2 * i] != 0x1e || image[at + 2 * i + 1] != i) return false;
            return true;
        }

        // A CustomAttribute row on MethodDef `row` whose type is CoreLib's IntrinsicAttribute.
        private static bool IsIntrinsic(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row)
        {
            if (counts[12] == 0) return false;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 12);
            if (table < 0) return false;
            int parentWidth = StandaloneSignatures.HasCustomAttribute(counts);
            int width = StandaloneSignatures.Width(counts, 12, layout[2], layout[3]);
            int constructorWidth = width - parentWidth - layout[3];
            int parent = row << 5; // HasCustomAttribute.MethodDef (tag 0).
            // The table is sorted by parent (ECMA-335 II.22): binary search for the first row of `row`.
            int low = 0, high = counts[12];
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (AttributeConstructors.ReadRowIndex(image, (uint)(table + middle * width), parentWidth) < parent)
                    low = middle + 1;
                else high = middle;
            }
            for (int i = low; i < counts[12]; i++)
            {
                uint at = (uint)(table + i * width);
                if (AttributeConstructors.ReadRowIndex(image, at, parentWidth) != parent) break;
                int constructor = AttributeConstructors.ReadRowIndex(image, at + (uint)parentWidth, constructorWidth);
                int type = AttributeConstructors.ReadType(image, heaps, layout, counts, constructor);
                if (type > 0 && (type & 7) == 0 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type >> 3,
                    "System.Runtime.CompilerServices", "IntrinsicAttribute")) return true;
            }
            return false;
        }
    }
}
