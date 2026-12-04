using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.ObjectLayouts;

namespace PortableCompiler
{
    // SZ-array interface dispatch executes the runtime's original enumerator
    // factory. Only the two VM operations that know the intrinsic array
    // receiver need a representation bridge.
    internal static class SzArrayEnumeration
    {
        // Swarm G4 (#232, ReadOnlyCollection<T>/Array.AsReadOnly over arrays): whether the SZ array `source` implements the
        // generic collection interface `target` with exactly its own element (no variance). `source` is a primitive vector
        // (int[] and uint[] share Ints, decision 0105; char/short/ushort share Packed16) or a registered T[] layout whose
        // element is String, a class, a struct or an enum (Stage 822: SZArrayHelper<T> over value elements copies them,
        // and an enum array's elements load and store as its underlying integer).
        internal static bool IsArrayInterface(int[] objects, int source, int target)
        {
            if (!IsArrayCollectionInterface(objects, target) || ArgumentCount(objects, target) != 1) return false;
            int argument = Argument(objects, target, 0);
            if (SignatureTypes.IsArray(source))
                return GenericScalar.IsScalar(argument) && ArrayTypeRefs.Storage(GenericScalar.Element(argument)) == source;
            if (source < FirstClass || source - FirstClass >= objects[0]) return false;
            int element = ArrayElementKey(objects, source);
            if (element == 0 || element != argument) return false;
            if (IsEnumKey(element)) return true;
            return element == SignatureTypes.String || element >= FirstClass && element - FirstClass < objects[0] &&
                ArrayElementKey(objects, element) == 0 && !IsInterface(objects, element);
        }

        // Whether an array of static type `source` can only be exactly that array at run time: a primitive vector, or an
        // array of String, a sealed class, a struct or an enum (value arrays have no covariance). An Animal[] may hold a
        // Dog[], which is another Wasm array type.
        internal static bool IsExactArrayType(int[] objects, int source)
        {
            if (SignatureTypes.IsArray(source)) return true;
            if (source < FirstClass || source - FirstClass >= objects[0]) return false;
            int element = ArrayElementKey(objects, source);
            if (IsEnumKey(element)) return true;
            return element == SignatureTypes.String || element >= FirstClass && element - FirstClass < objects[0] &&
                (IsSealed(objects, element) || IsValueType(objects, element));
        }

        internal static bool IsEnumerable(byte[] image, int[] layout, int[] heaps, int row) =>
            IsCoreType(image, layout, heaps, row, "System.Collections.Generic", "IEnumerable`1");

        internal static bool IsList(byte[] image, int[] layout, int[] heaps, int row)
        {
            const string Collections = "System.Collections.Generic";
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                (NamedDefinition(image, heaps, layout, counts, first, row, Collections, "IList`1") ||
                 NamedDefinition(image, heaps, layout, counts, first, row, Collections, "ICollection`1") ||
                 NamedDefinition(image, heaps, layout, counts, first, row, Collections, "IReadOnlyList`1") ||
                 NamedDefinition(image, heaps, layout, counts, first, row, Collections, "IReadOnlyCollection`1"));
        }

        private static bool IsCoreType(byte[] image, int[] layout, int[] heaps, int row, string space, string name)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                NamedDefinition(image, heaps, layout, counts, first, row, space, name);
        }

        internal static bool IsFactory(byte[] image, int[] layout, int[] heaps, int row)
        {
            int owner = Owner(image, heaps, layout, row, false);
            if (owner < 1 || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x2050) != 0 ||
                MethodDefinitions.ReadColumn(image, layout, row, 0) == 0) return false;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            return MatchesAscii(image, heaps, name, "InternalArray__IEnumerable_GetEnumerator") &&
                    IsCoreType(image, layout, heaps, owner, "System", "Array") ||
                MatchesAscii(image, heaps, name, "GetEnumerator") &&
                    IsCoreType(image, layout, heaps, owner, "System", "SZArrayHelper");
        }

        internal static bool IsArrayLength(byte[] image, int[] layout, int[] heaps, int row)
        {
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            if (!MatchesAscii(image, heaps, name, "get_Length") ||
                !IsCoreType(image, layout, heaps, Owner(image, heaps, layout, row, false), "System", "Array")) return false;
            var cursor = new int[1];
            int end = SignatureReader.ReadInstance(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 0, cursor);
            return end >= 0 && SignatureReader.TakeElement(image, cursor, end, SignatureReader.Int32) && cursor[0] == end;
        }

        // Decision 0218: the same Unsafe.As<T>(object) named through a MemberRef (user code).
        internal static bool IsUnsafeAsReference(byte[] image, int[] layout, int[] heaps, int[] counts, int target)
        {
            if ((target & 1) == 0) return false;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, reference) < 0 ||
                !SpanMetadata.MatchReference(image, layout, heaps, counts, reference, "System.Runtime.CompilerServices", "Unsafe") ||
                !MatchesAscii(image, heaps, (uint)reference[4], "As")) return false;
            int blob = reference[5];
            if (blob < 1 || !Fits((uint)blob, 7, (uint)heaps[1])) return false;
            int at = heaps[0] + blob;
            // GENERIC, 1 type argument, 1 parameter, returns !!0, takes object.
            return image[at] == 6 && image[at + 1] == 0x10 && image[at + 2] == 1 && image[at + 3] == 1 &&
                image[at + 4] == 0x1e && image[at + 5] == 0 && image[at + 6] == 0x1c;
        }

        internal static bool IsArrayCast(byte[] image, int[] layout, int[] heaps, int[] counts, int target)
        {
            if ((target & 1) != 0) return false;
            int row = target >> 1;
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.CompilerServices",
                    "Unsafe", "As", new byte[] { 0x10, 1, 1, 0x1e, 0, 0x1c }, true);
        }

        internal static int Bind(BundleImages bundle, int[] objects, int vector, int declared, int owner, int row,
            int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets,
            int[] signatures, int functions, MethodInstantiations instantiations)
        {
            if (instantiations == null || !IsArrayInterface(objects, vector, declared) || AssemblyOf(objects, declared) != owner)
                return -2;
            bool enumerable = IsArrayEnumerableInterface(objects, declared);
            byte[] image = bundle.Get(owner);
            var heaps = new int[8];
            var layout = new int[4];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            uint name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
            if (Owner(image, heaps, layout, row, false) != TypeDef(objects, declared) ||
                enumerable && !MatchesAscii(image, heaps, name, "GetEnumerator")) return -2;

            var identity = new int[2];
            int found = RuntimeTypeTokens.FindCoreType(bundle, "SZArrayHelper", identity);
            if (found == -6 && enumerable) found = RuntimeTypeTokens.FindCoreType(bundle, "Array", identity);
            if (found == -6) return -2;
            if (found < 0 || identity[0] != owner) return found < 0 ? found : -2;
            var range = new int[2];
            int status = VirtualSlotMetadata.ReadMethodRange(image, heaps, layout, identity[1], range);
            if (status < 0) return status;
            int factory = 0;
            for (int candidate = range[0]; candidate < range[1]; candidate++)
            {
                // #232 (List<T>(IEnumerable<T>) calls ICollection<T>.Count and CopyTo on the source): SZArrayHelper supplies
                // ICollection<T> and IList<T> members as generic instance methods of the same names, which read the
                // array through Unsafe.As<T[]>(this), the bridge the enumerator factory already uses.
                bool matches = enumerable ? IsFactory(image, layout, heaps, candidate) :
                    (MethodDefinitions.ReadColumn(image, layout, candidate, 2) & 0x10) == 0 &&
                    AssemblyReferences.SameString(image, heaps, (int)name, image, heaps,
                        MethodDefinitions.ReadColumn(image, layout, candidate, 3));
                if (!matches) continue;
                if (factory != 0) return -5;
                factory = candidate;
            }
            if (factory == 0) return -2;
            // T is the interface's own argument (a primitive vector has no element key; IsArrayInterface proved they agree).
            var arguments = new[] { Argument(objects, declared, 0) };
            int bound = instantiations.Find(owners, rows, contexts, functions, owner, factory, 0, arguments);
            if (bound >= 0) return bound;
            status = MethodCompiler.Register(bundle, image, layout, heaps, owner, factory, 0,
                owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions,
                receiverOverride: vector, methodArguments: arguments);
            if (status < 0) return status;
            instantiations.Record(functions, owners.Length, arguments);
            return functions;
        }
    }
}
