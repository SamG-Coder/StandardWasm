using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    internal static class EventMetadata
    {
        internal const int Empty = 1, Construct = 2, ConstructHandler = 3, InvokeHandler = 4, CombineHandler = 5, RemoveHandler = 6;
        // Delegate.op_Equality and op_Inequality (#256): 7 is the private ExchangeMember.
        internal const int DelegateEqual = 8, DelegateNotEqual = 9;
        private const int DelegateType = ObjectLayouts.DelegateReference, InterlockedType = 257;
        private const int ExchangeMember = 7;

        internal static int Reference(byte[] image, int[] heaps, int[] methods, int coded)
        {
            int kind = coded & 3;
            if (kind > 1) return 0;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return 0;
            if (kind == 0)
            {
                // A caller's platform TypeRef and the defining CoreLib TypeDef
                // share the same compiler-owned representation.
                if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, methods, counts)) return 0;
                int row = coded >> 2;
                if (ObjectLayouts.NamedDefinition(image, heaps, methods, counts, first, row, "System", "EventHandler"))
                    return ObjectLayouts.EventHandlerReference;
                if (ObjectLayouts.NamedDefinition(image, heaps, methods, counts, first, row, "System", "EventArgs"))
                    return ObjectLayouts.EventArgsReference;
                return ObjectLayouts.NamedDefinition(image, heaps, methods, counts, first, row, "System", "Delegate")
                    ? DelegateType : 0;
            }
            int type = ReadType(image, heaps, methods, counts, first, coded >> 2);
            return type == InterlockedType ? 0 : type;
        }

        internal static bool IsHandlerExchange(byte[] image, int[] heaps, int[] methods, int row)
        {
            int type = ExchangeArgument(image, heaps, methods, row);
            if (type <= 0 || (type & 3) != 1) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && ReadType(image, heaps, methods, counts, first, type >> 2) == ObjectLayouts.EventHandlerReference;
        }

        // The TypeDefOrRef coded class argument T of a MethodSpec for the platform
        // Interlocked.CompareExchange<T>(ref T, T, T) MemberRef, or 0 (Stage 221: a field-like event of
        // any delegate type uses it).
        internal static int ExchangeArgument(byte[] image, int[] heaps, int[] methods, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return 0;
            var signature = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, methods, counts, row, signature) < 0)
                return 0;
            int member = signature[MethodSpecifications.Target];
            if ((member & 1) != 1 || Member(image, heaps, methods, member >> 1) != ExchangeMember ||
                signature[MethodSpecifications.Arity] != 1)
                return 0;
            int argument = signature[MethodSpecifications.Arguments], end = signature[MethodSpecifications.End];
            if (image[argument] != 0x12) return 0;
            var next = new int[1];
            int type = CompressedUnsigned(image, argument + 1, end, next);
            return type > 0 && next[0] == end && (type & 3) != 2 ? type : 0;
        }

        // Swarm G4 (#329): the GENERICINST argument of the same CompareExchange<T> MethodSpec, for a
        // field-like event of a closed generic delegate type (event EventHandler<T>, Action<T>).
        // range[0..1] receives the argument's signature bytes [start, end); false otherwise.
        internal static bool ExchangeInstantiation(byte[] image, int[] heaps, int[] methods, int row, int[] range)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return false;
            var signature = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, methods, counts, row, signature) < 0) return false;
            int member = signature[MethodSpecifications.Target];
            if ((member & 1) != 1 || Member(image, heaps, methods, member >> 1) != ExchangeMember ||
                signature[MethodSpecifications.Arity] != 1)
                return false;
            int argument = signature[MethodSpecifications.Arguments], end = signature[MethodSpecifications.End];
            if (argument >= end || image[argument] != 0x15) return false;
            range[0] = argument;
            range[1] = end;
            return true;
        }

        internal static int Member(byte[] image, int[] heaps, int[] methods, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || row < 1 || row > counts[10]) return 0;
            int table = MetadataTableRows.TableStart(heaps, methods, counts, 10);
            if (table < 0) return 0;
            int strings = methods[2], blobs = methods[3];
            int width = StandaloneSignatures.Width(counts, 10, strings, blobs);
            int parentWidth = width - strings - blobs;
            uint at = (uint)(table + (row - 1) * width);
            uint parent = Index(image, at, parentWidth);
            if ((parent & 7) != 1) return 0;
            int type = ReadType(image, heaps, methods, counts, first, (int)(parent >> 3));
            if (type == 0) return 0;

            uint name = Index(image, at + (uint)parentWidth, strings);
            uint blob = Index(image, at + (uint)(parentWidth + strings), blobs);
            if (blob == 0 || blob >= (uint)heaps[1]) return 0;
            int end = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + (int)blob, end, next);
            int signature = next[0];
            if (size < 3 || size > end - signature) return 0;
            if (type == InterlockedType)
            {
                // static generic T CompareExchange<T>(ref T, T, T)
                return size == 12 && U32(image, (uint)signature) == 0x1e030110 &&
                    U32(image, (uint)signature + 4) == 0x001e1000 && U32(image, (uint)signature + 8) == 0x001e001e &&
                    Name(image, heaps, name, 15, 0x706d6f43, 0x45657261, 0x61686378, 0x65676e)
                    ? ExchangeMember : 0;
            }
            if (type == DelegateType)
            {
                if (image[signature] != 0 || image[signature + 1] != 2) return 0;
                // static bool op_Equality(Delegate, Delegate) and op_Inequality: C#'s == and != on
                // any delegate type.
                if (size == 7 && image[signature + 2] == 0x02 && (MatchesAscii(image, heaps, name, "op_Equality") ||
                    MatchesAscii(image, heaps, name, "op_Inequality")))
                {
                    int operand = signature + 3;
                    for (int i = 0; i < 2; i++)
                    {
                        if (image[operand] != 0x12) return 0;
                        int reference = CompressedUnsigned(image, operand + 1, signature + size, next);
                        if ((reference & 3) != 1 || ReadType(image, heaps, methods, counts, first, reference >> 2) != DelegateType)
                            return 0;
                        operand = next[0];
                    }
                    if (operand != signature + size) return 0;
                    return MatchesAscii(image, heaps, name, "op_Equality") ? DelegateEqual : DelegateNotEqual;
                }
                int member;
                if (Name(image, heaps, name, 7, 0x626d6f43, 0x656e69, 0)) // Combine
                    member = CombineHandler;
                else if (Name(image, heaps, name, 6, 0x6f6d6552, 0x6576, 0)) // Remove
                    member = RemoveHandler;
                else return 0;
                int cursor = signature + 2;
                for (int i = 0; i < 3; i++)
                {
                    if (cursor >= signature + size || image[cursor] != 0x12) return 0;
                    int reference = CompressedUnsigned(image, cursor + 1, signature + size, next);
                    if ((reference & 3) != 1 || ReadType(image, heaps, methods, counts, first, reference >> 2) != DelegateType)
                        return 0;
                    cursor = next[0];
                }
                return cursor == signature + size ? member : 0;
            }
            if (type == ObjectLayouts.EventHandlerReference)
            {
                // HASTHIS, two arguments, void result, object first argument.
                if (size < 5 || U32(image, (uint)signature) != 0x1c010220) return 0;
                if (size == 5 && image[signature + 4] == 0x18 &&
                    Name(image, heaps, name, 5, 0x6f74632e, 0x72, 0)) // .ctor(object, native int)
                    return ConstructHandler;
                if (image[signature + 4] != 0x12 ||
                    !Name(image, heaps, name, 6, 0x6f766e49, 0x656b, 0)) return 0; // Invoke
                int argument = CompressedUnsigned(image, signature + 5, signature + size, next);
                return next[0] == signature + size && IsArgs(image, heaps, methods, counts, first, argument) ? InvokeHandler : 0;
            }
            if (size == 3 && image[signature] == 0x20 && image[signature + 1] == 0 && image[signature + 2] == 1 &&
                Name(image, heaps, name, 5, 0x6f74632e, 0x72, 0)) // .ctor
                return Construct;
            if (image[signature] != 6 || image[signature + 1] != 0x12 ||
                !Name(image, heaps, name, 5, 0x74706d45, 0x79, 0)) // Empty
                return 0;
            int coded = CompressedUnsigned(image, signature + 2, signature + size, next);
            return next[0] == signature + size && IsArgs(image, heaps, methods, counts, first, coded) ? Empty : 0;
        }

        private static bool IsArgs(byte[] image, int[] heaps, int[] methods, int[] counts, int first, int coded) =>
            (coded & 3) == 1 && ReadType(image, heaps, methods, counts, first, coded >> 2) == ObjectLayouts.EventArgsReference;

        private static int ReadType(byte[] image, int[] heaps, int[] methods, int[] counts, int first, int row)
        {
            if (row < 1 || row > counts[1]) return 0;
            int strings = methods[2];
            int scopeWidth = counts[0] < 16384 && counts[1] < 16384 && counts[26] < 16384 && counts[35] < 16384 ? 2 : 4;
            int guid = (image[heaps[4] + 6] & 2) == 0 ? 2 : 4;
            int typeRefs = first + counts[0] * (2 + strings + 3 * guid);
            uint at = (uint)(typeRefs + (row - 1) * (scopeWidth + 2 * strings));
            uint scope = Index(image, at, scopeWidth);
            if ((scope & 3) != 2 || scope >> 2 == 0 || scope >> 2 > (uint)counts[35]) return 0;
            uint name = Index(image, at + (uint)scopeWidth, strings);
            int type;
            if (Name(image, heaps, name, 9, 0x6e657645, 0x67724174, 0x73)) // EventArgs
                type = ObjectLayouts.EventArgsReference;
            else if (Name(image, heaps, name, 12, 0x6e657645, 0x6e614874, 0x72656c64)) // EventHandler
                type = ObjectLayouts.EventHandlerReference;
            else if (Name(image, heaps, name, 8, 0x656c6544, 0x65746167, 0)) // Delegate
                type = DelegateType;
            else if (Name(image, heaps, name, 11, 0x65746e49, 0x636f6c72, 0x64656b)) // Interlocked
                type = InterlockedType;
            else return 0;
            uint ns = Index(image, at + (uint)(scopeWidth + strings), strings);
            if (type == InterlockedType ? !Name(image, heaps, ns, 16, 0x74737953, 0x542e6d65, 0x61657268, 0x676e6964) :
                !Name(image, heaps, ns, 6, 0x74737953, 0x6d65, 0))
                return 0;

            // The .NET Standard facade, mscorlib, System.Runtime and CoreLib all
            // name the same platform types. A compiled .NET app reaches them
            // through System.Runtime, and the framework through CoreLib.
            int assembly = (int)(scope >> 2);
            return (type == InterlockedType
                ? PlatformAssemblyIdentity.IsThreadingAssembly(image, heaps, methods, counts, assembly)
                : PlatformAssemblyIdentity.IsPlatformAssembly(image, heaps, methods, counts, assembly, includeRuntimeExtensions: false)) ? type : 0;
        }

        // CLR metadata names are UTF-8. These ASCII signatures are packed in
        // little-endian words so the scalar bootstrap can compile the matcher.
        private static bool Name(byte[] image, int[] heaps, uint index, int length, uint first, uint second, uint third,
            uint fourth = 0)
        {
            if (index == 0 || !Fits(index, (uint)length + 1, (uint)heaps[3])) return false;
            uint start = (uint)heaps[2] + index;
            for (int i = 0; i < length; i++)
            {
                uint word = i < 4 ? first : i < 8 ? second : i < 12 ? third : fourth;
                if (image[start + (uint)i] != unchecked((byte)(word >> ((i & 3) * 8)))) return false;
            }
            return image[start + (uint)length] == 0;
        }

        private static uint Index(byte[] image, uint at, int width) => width == 2 ? U16(image, at) : U32(image, at);
    }
}
