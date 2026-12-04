using static PeLibrary.ImageBytes;
using static PeLibrary.PlatformTypeReferences;

namespace PeLibrary
{
    internal static class ReflectionMembers
    {
        internal const int TypeModule = 1, TypeAssembly = 2, ModuleAssembly = 3, ModuleName = 4,
            ResourceStream = 5, ExecutingAssembly = 6, TypeName = 7, TypeNamespace = 8, AssemblyGetType = 9,
            TypeFullName = 10,
            // Swarm G4 (#232): Assembly.GetManifestResourceStream(Type, string), as System.Drawing.Icon(Type, string) reads
            // `type.Module.Assembly.GetManifestResourceStream(type, resource)`.
            ResourceStreamTyped = 11;

        // CoreClrEntryInternal: CoreCLR's `static RuntimeAssembly GetEntryAssemblyInternal()`, whose body fills a
        // local through the GetEntryAssemblyNative QCall (ObjectHandleOnStack). Like Mono's leaf, its call
        // reads the canonical entry-assembly descriptor (#232).
        internal const int EntryGetter = 1, EntrySetter = 2, MonoEntryLeaf = 3, CoreClrEntryInternal = 4;

        internal static bool IsCoreAssemblyEqualityCall(byte[] image, int[] heaps, int[] layout, int caller, int target)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, caller, 2) & 0x2057) != 0x16 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, caller, 3), "op_Equality") ||
                (MethodDefinitions.ReadColumn(image, layout, target, 2) & 0x2057) != 0x46 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, target, 3), "Equals")) return false;
            var counts = new int[45];
            if (CoreGetter(image, heaps, layout, caller, counts, "System.Reflection", "Assembly") < 0) return false;
            int assembly = ObjectLayouts.Owner(image, heaps, layout, caller, false);
            int root = ObjectLayouts.Owner(image, heaps, layout, target, false);
            if (root < 1 || !ObjectLayouts.IsCoreObjectType(image, heaps, layout, root << 2)) return false;

            var cursor = new int[1];
            int callerEnd = SignatureReader.ReadStatic(image, heaps, MethodDefinitions.ReadColumn(image, layout, caller, 4), 2, cursor);
            if (callerEnd < 0 || !SignatureReader.TakeElement(image, cursor, callerEnd, SignatureReader.Boolean) ||
                SignatureReader.ReadClass(image, cursor, callerEnd) != assembly << 2 ||
                SignatureReader.ReadClass(image, cursor, callerEnd) != assembly << 2 || cursor[0] != callerEnd) return false;
            int targetEnd = SignatureReader.ReadInstance(image, heaps, MethodDefinitions.ReadColumn(image, layout, target, 4), 1, cursor);
            return targetEnd >= 0 && SignatureReader.TakeElement(image, cursor, targetEnd, SignatureReader.Boolean) &&
                SignatureReader.TakeElement(image, cursor, targetEnd, 0x1c) && cursor[0] == targetEnd;
        }

        internal static int CoreEntryAssemblyMember(byte[] image, int[] heaps, int[] layout, int row)
        {
            int flags = MethodDefinitions.ReadColumn(image, layout, row, 2);
            if ((flags & 0x2050) != 0x10) return 0;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int kind = MatchesAscii(image, heaps, name, "GetEntryAssembly") ? EntryGetter :
                MatchesAscii(image, heaps, name, "SetEntryAssembly") ? EntrySetter :
                MatchesAscii(image, heaps, name, "GetEntryAssemblyNative") ? MonoEntryLeaf :
                MatchesAscii(image, heaps, name, "GetEntryAssemblyInternal") ? CoreClrEntryInternal : 0;
            if (kind == 0) return 0;
            int impl = MethodDefinitions.ReadColumn(image, layout, row, 1);
            int rva = MethodDefinitions.ReadColumn(image, layout, row, 0);
            if (kind == MonoEntryLeaf ? impl != 0x1000 || rva != 0 : impl != 0 || rva == 0) return 0;
            var counts = new int[45];
            int first = CoreGetter(image, heaps, layout, row, counts, "System.Reflection", "Assembly");
            if (first < 0) return 0;
            var cursor = new int[1];
            bool setter = kind == EntrySetter;
            int end = SignatureReader.ReadStatic(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4),
                setter ? 1 : 0, cursor);
            if (end < 0 || setter && !SignatureReader.TakeElement(image, cursor, end, 1)) return 0;
            int type = SignatureReader.ReadClass(image, cursor, end);
            // CoreCLR's internal getter returns the RuntimeAssembly subclass, the descriptor's own class.
            if (kind == CoreClrEntryInternal)
                return cursor[0] == end && (type & 3) == 0 &&
                    ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type >> 2, "System.Reflection", "RuntimeAssembly")
                    ? kind : 0;
            return cursor[0] == end && (type & 3) == 0 && type >> 2 == ObjectLayouts.Owner(image, heaps, layout, row, false)
                ? kind : 0;
        }

        internal static bool IsCoreAssemblyGetType(byte[] image, int[] heaps, int[] layout, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x57) != 0x46 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetType"))
                return false;
            var counts = new int[45];
            int first = CoreGetter(image, heaps, layout, row, counts, "System.Reflection", "Assembly");
            if (first < 0) return false;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 3, cursor);
            int type = end < 0 ? -1 : SignatureReader.ReadClass(image, cursor, end);
            return type > 0 && (type & 3) == 0 &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, type >> 2, "System", "Type") &&
                TypeLookupFlags(image, cursor[0], end);
        }

        private static bool TypeLookupFlags(byte[] image, int start, int end) =>
            end - start == 3 && image[start] == 0x0e && image[start + 1] == 2 && image[start + 2] == 2;

        internal static bool IsTypeText(int member) => member == TypeName || member == TypeNamespace || member == TypeFullName;

        internal static bool IsCoreTypeAssemblyGetter(byte[] image, int[] heaps, int[] layout, int row)
        {
            if (!IsAbstractGetter(image, heaps, layout, row, "get_Assembly")) return false;
            var counts = new int[45];
            int first = CoreGetter(image, heaps, layout, row, counts, "System", "Type");
            if (first < 0) return false;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 0, cursor);
            if (end < 0 || !SignatureReader.TakeElement(image, cursor, end, 0x12)) return false;
            int result = CompressedUnsigned(image, cursor[0], end, cursor);
            return result > 0 && (result & 3) == 0 && cursor[0] == end &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, result >> 2, "System.Reflection", "Assembly");
        }

        internal static int CoreTypeTextGetter(byte[] image, int[] heaps, int[] layout, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x450) != 0x440) return 0;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            int kind = MatchesAscii(image, heaps, name, "get_Namespace") ? TypeNamespace :
                MatchesAscii(image, heaps, name, "get_FullName") ? TypeFullName :
                MatchesAscii(image, heaps, name, "get_Name") ? TypeName : 0;
            if (kind == 0) return 0;
            var counts = new int[45];
            bool simpleName = kind == TypeName;
            if (CoreGetter(image, heaps, layout, row, counts, simpleName ? "System.Reflection" : "System",
                simpleName ? "MemberInfo" : "Type") < 0) return 0;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 0, cursor);
            return end >= 0 && SignatureReader.TakeElement(image, cursor, end, 0x0e) && cursor[0] == end ? kind : 0;
        }

        private static bool IsAbstractGetter(byte[] image, int[] heaps, int[] layout, int row, string name) =>
            (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x450) == 0x440 &&
            MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name);

        private static int CoreGetter(byte[] image, int[] heaps, int[] layout, int row, int[] counts, string space, string type)
        {
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return -1;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return owner >= 1 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, space, type) ? first : -1;
        }

        internal static int Identify(byte[] image, int[] heaps, int[] layout, int row, bool staticCall)
        {
            var member = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, member) < 0 ||
                member[AssemblyReferences.Depth] != 0) return 0;
            if (staticCall && !MatchesAscii(image, heaps, (uint)member[4], "GetExecutingAssembly")) return 0;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return 0;
            int owner = PlatformTypeReferences.Identify(image, heaps, layout, counts, first, member[AssemblyReferences.Leaf]);
            bool typeName = !staticCall && (owner == Type || owner == TypeBase) &&
                MatchesAscii(image, heaps, (uint)member[4], "get_Name");
            if (owner != Type && owner != Module && owner != Assembly && !typeName) return 0;

            uint heap = (uint)heaps[2], length = (uint)heaps[3], name = (uint)member[4];
            int kind = 0, result = 0;
            if (staticCall)
            {
                if (owner != Assembly) return 0;
                kind = ExecutingAssembly;
                result = Assembly;
            }
            else if (owner == Assembly)
            {
                if (MatchesAscii(image, heaps, name, "GetManifestResourceStream"))
                {
                    int signatureBlob = member[5];
                    bool typed = signatureBlob > 0 && signatureBlob < heaps[1] - 2 && image[heaps[0] + signatureBlob + 2] == 2;
                    kind = typed ? ResourceStreamTyped : ResourceStream;
                    result = Stream;
                }
                else if (MatchesAscii(image, heaps, name, "GetType"))
                {
                    kind = AssemblyGetType;
                    result = Type;
                }
                else return 0;
            }
            else if (owner == Type && Named(image, heap, length, name, 10, 0x5f746567, 0x75646f4d, 0x656c)) // get_Module
            {
                kind = TypeModule;
                result = Module;
            }
            else if (Named(image, heap, length, name, 12, 0x5f746567, 0x65737341, 0x796c626d)) // get_Assembly
            {
                kind = owner == Type ? TypeAssembly : ModuleAssembly;
                result = Assembly;
            }
            else if (typeName)
            {
                kind = TypeName;
                result = String;
            }
            else if (owner == Type && MatchesAscii(image, heaps, name, "get_Namespace"))
            {
                kind = TypeNamespace;
                result = String;
            }
            else if (owner == Type && MatchesAscii(image, heaps, name, "get_FullName"))
            {
                kind = TypeFullName;
                result = String;
            }
            else if (owner == Module && Named(image, heap, length, name, 8, 0x5f746567, 0x656d614e, 0)) // get_Name
            {
                kind = ModuleName;
                result = String;
            }
            if (kind == 0) return 0;

            int blob = member[5], limit = heaps[0] + heaps[1];
            if (blob <= 0 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0];
            int parameters = kind == AssemblyGetType ? 3 : kind == ResourceStream ? 1 : kind == ResourceStreamTyped ? 2 : 0;
            int convention = staticCall ? 0 : 0x20;
            if (size < 3 || size > limit - start || image[start] != convention || image[start + 1] != parameters) return 0;
            if (result == String) return size == 3 && image[start + 2] == 0x0e ? kind : 0;
            if (image[start + 2] != 0x12) return 0;
            int end = start + size;
            int type = CompressedUnsigned(image, start + 3, end, next);
            int tail = next[0];
            if (kind == ResourceStreamTyped)
            {
                // (class System.Type, string)
                if (tail >= end || image[tail] != 0x12) return 0;
                int parameterType = CompressedUnsigned(image, tail + 1, end, next);
                if (parameterType <= 0 || (parameterType & 3) != 1 || next[0] != end - 1 || image[end - 1] != 0x0e ||
                    PlatformTypeReferences.Identify(image, heaps, layout, counts, first, parameterType >> 2) != Type) return 0;
            }
            else if (kind == AssemblyGetType ? !TypeLookupFlags(image, tail, end) :
                end - tail != parameters || (parameters == 1 && image[tail] != 0x0e)) return 0;
            return type > 0 && (type & 3) == 1 &&
                PlatformTypeReferences.Identify(image, heaps, layout, counts, first, type >> 2) == result ? kind : 0;
        }
    }
}
