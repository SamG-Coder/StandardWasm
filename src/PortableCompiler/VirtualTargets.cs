using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0105 amendment (#232): the method bodies a `callvirt` of a MethodDef can run, over the closed world of the
    // bundle. A Wasm module loads no further code, so every class that can be a receiver is a TypeDef of a bundle image.
    //
    //   - A non-virtual method is its only target (callvirt then only adds the null check).
    //   - For a virtual slot declared by class D, every class of D's image that derives from D (through TypeDef or
    //     generic-instance TypeSpec bases, to a fixpoint) contributes each virtual method with the slot's name and
    //     exactly its signature blob, plus every MethodImpl body of such a class that names the slot. D's own body
    //     counts unless the slot is abstract. Extra candidates (a `new virtual` with the same signature) only make the
    //     set larger, never unsound.
    //   - Another bundle image could derive from D (or one of its derived classes) through a TypeRef. When any TypeDef
    //     of another image has a base (TypeRef, or the generic definition of a TypeSpec base) naming the outermost type
    //     of a class in the set, the targets are unknown.
    //   - An interface slot's classes are those of its image that implement the interface (or an interface of the image
    //     extending it), directly or through a generic instance, and every class derived from them (Implementers). If
    //     another bundle image implements one of those interfaces, the targets are unknown (ImplementedElsewhere).
    //   - Malformed metadata is unknown too.
    // Find returns the number of targets written to `targets` (MethodDef rows of `image`), or -1 when unknown.
    internal static class VirtualTargets
    {
        internal static int Find(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int slot, int[] targets)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 || slot < 1 || slot > counts[6]) return -1;
            int flags = MethodDefinitions.ReadColumn(image, layout, slot, 2);
            int count = 0;
            if ((flags & 0x40) == 0)
            {
                if (targets.Length < 1) return -1;
                targets[count++] = slot;
                return count;
            }
            int declaring = ObjectLayouts.Owner(image, heaps, layout, slot, false);
            if (declaring < 1) return -1;
            bool interfaceSlot = (ObjectLayouts.TypeDefinitionFlags(image, heaps, layout, declaring) & 0x20) != 0;
            bool[] derived = interfaceSlot ? Implementers(image, layout, heaps, counts, declaring) :
                Derived(image, layout, heaps, counts, declaring);
            if (derived == null || DerivedElsewhere(bundle, image, layout, heaps, counts, owner, derived) ||
                interfaceSlot && ImplementedElsewhere(bundle, image, layout, heaps, counts, owner, derived)) return -1;
            int name = MethodDefinitions.ReadColumn(image, layout, slot, 3);
            int signature = MethodDefinitions.ReadColumn(image, layout, slot, 4);
            var range = new int[2];
            for (int type = 1; type <= counts[2]; type++)
            {
                if (!derived[type]) continue;
                if (VirtualSlotMetadata.ReadMethodRange(image, heaps, layout, type, range) < 0) return -1;
                for (int row = range[0]; row < range[1]; row++)
                {
                    if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x40) == 0 ||
                        MethodDefinitions.ReadColumn(image, layout, row, 3) != name ||
                        !SameBlob(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), signature)) continue;
                    count = Add(image, layout, targets, count, row);
                    if (count < 0) return -1;
                }
            }
            count = AddMethodImpls(image, layout, heaps, counts, derived, slot, name, targets, count);
            return count;
        }

        // Whether TypeDef `type` and every class of its image derived from it are the whole hierarchy: no other bundle image
        // derives from any of them (as Find requires before it lists targets).
        internal static bool ClosedHierarchy(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int type)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 || type < 1 || type > counts[2]) return false;
            bool[] derived = Derived(image, layout, heaps, counts, type);
            return derived != null && !DerivedElsewhere(bundle, image, layout, heaps, counts, owner, derived);
        }

        // A body to run: abstract methods (no RVA) contribute nothing.
        private static int Add(byte[] image, int[] layout, int[] targets, int count, int row)
        {
            if (MethodDefinitions.ReadColumn(image, layout, row, 0) == 0) return count;
            for (int i = 0; i < count; i++) if (targets[i] == row) return count;
            if (count >= targets.Length) return -1;
            targets[count] = row;
            return count + 1;
        }

        // Interface slots: the interface, every interface of this image that extends it, every class that implements one
        // of those (InterfaceImpl, directly or through a generic instance), and every class derived from such a class.
        private static bool[] Implementers(byte[] image, int[] layout, int[] heaps, int[] counts, int declaring)
        {
            var set = new bool[counts[2] + 1];
            set[declaring] = true;
            if (counts[9] == 0) return set;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 9);
            if (table < 0) return null;
            int classWidth = counts[2] < 65536 ? 2 : 4;
            int interfaceWidth = counts[2] < 16384 && counts[1] < 16384 && counts[27] < 16384 ? 2 : 4;
            for (bool changed = true; changed;)
            {
                changed = false;
                for (int i = 0; i < counts[9]; i++)
                {
                    uint at = (uint)(table + i * (classWidth + interfaceWidth));
                    int type = Index(image, at, classWidth);
                    int coded = Index(image, at + (uint)classWidth, interfaceWidth);
                    if (type < 1 || type > counts[2] || set[type]) continue;
                    int target = (coded & 3) == 0 ? coded >> 2 : (coded & 3) == 2 ?
                        GenericDefinition(image, layout, heaps, counts, coded >> 2) : 0;
                    if ((coded & 3) == 2) target = (target & 3) == 0 ? target >> 2 : 0;
                    if (target < 1 || target > counts[2] || !set[target]) continue;
                    set[type] = true;
                    changed = true;
                }
                // Classes derived from an implementer implement the interface too.
                for (int type = 2; type <= counts[2]; type++)
                {
                    if (set[type]) continue;
                    int extends = ObjectLayouts.TypeDefinitionBase(image, heaps, layout, type);
                    if (extends < 0) return null;
                    int baseType = (extends & 3) == 0 ? extends >> 2 : 0;
                    if ((extends & 3) == 2)
                    {
                        int definition = GenericDefinition(image, layout, heaps, counts, extends >> 2);
                        if ((definition & 3) == 0) baseType = definition >> 2;
                    }
                    if (baseType < 1 || baseType > counts[2] || !set[baseType]) continue;
                    set[type] = true;
                    changed = true;
                }
            }
            return set;
        }

        // Whether another bundle image implements (InterfaceImpl through a TypeRef, or a generic instance of one) an
        // interface of the set: its classes would be targets this image cannot list. Unreadable metadata counts as yes.
        private static bool ImplementedElsewhere(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts,
            int owner, bool[] set)
        {
            var names = new int[2];
            var reference = new int[AssemblyReferences.SymbolWidth];
            for (int other = 0; other < bundle.Count; other++)
            {
                if (other == owner) continue;
                byte[] candidate = bundle.Get(other);
                var candidateLayout = new int[4];
                var candidateHeaps = new int[8];
                if (CompressedTables.FindWithHeaps(candidate, candidateLayout, candidateHeaps) < 0) return true;
                var candidateCounts = new int[45];
                if (MetadataTableRows.ReadCounts(candidate, candidateHeaps[4], candidateHeaps[5], candidateCounts) < 0) return true;
                if (candidateCounts[9] == 0) continue;
                int table = MetadataTableRows.TableStart(candidateHeaps, candidateLayout, candidateCounts, 9);
                if (table < 0) return true;
                int classWidth = candidateCounts[2] < 65536 ? 2 : 4;
                int interfaceWidth = candidateCounts[2] < 16384 && candidateCounts[1] < 16384 && candidateCounts[27] < 16384 ? 2 : 4;
                for (int i = 0; i < candidateCounts[9]; i++)
                {
                    int coded = Index(candidate, (uint)(table + i * (classWidth + interfaceWidth) + classWidth), interfaceWidth);
                    if ((coded & 3) == 2) coded = GenericDefinition(candidate, candidateLayout, candidateHeaps, candidateCounts, coded >> 2);
                    if ((coded & 3) != 1) continue;
                    int found = AssemblyReferences.ReadType(candidate, candidateHeaps, candidateLayout, coded >> 2, reference);
                    if (found == -1) return true;
                    if (found < 0) continue;
                    for (int type = 1; type <= counts[2]; type++)
                    {
                        if (!set[type] || (ObjectLayouts.TypeDefinitionFlags(image, heaps, layout, type) & 0x20) == 0 ||
                            ObjectLayouts.TypeDefinitionNames(image, heaps, layout, type, names) < 0) continue;
                        if (AssemblyReferences.SameString(image, heaps, names[0], candidate, candidateHeaps, reference[2]) &&
                            AssemblyReferences.SameString(image, heaps, names[1], candidate, candidateHeaps, reference[3]))
                            return true;
                    }
                }
            }
            return false;
        }

        // TypeDefs of this image that are `declaring` or derive from it, through TypeDef bases or a TypeSpec base whose
        // generic definition is such a TypeDef. null on malformed metadata.
        private static bool[] Derived(byte[] image, int[] layout, int[] heaps, int[] counts, int declaring)
        {
            var derived = new bool[counts[2] + 1];
            derived[declaring] = true;
            for (bool changed = true; changed;)
            {
                changed = false;
                for (int type = 2; type <= counts[2]; type++)
                {
                    if (derived[type]) continue;
                    int extends = ObjectLayouts.TypeDefinitionBase(image, heaps, layout, type);
                    if (extends < 0) return null;
                    int baseType = 0;
                    if ((extends & 3) == 0) baseType = extends >> 2;
                    else if ((extends & 3) == 2)
                    {
                        int definition = GenericDefinition(image, layout, heaps, counts, extends >> 2);
                        if ((definition & 3) == 0) baseType = definition >> 2;
                    }
                    if (baseType > 0 && baseType <= counts[2] && derived[baseType])
                    {
                        derived[type] = true;
                        changed = true;
                    }
                }
            }
            return derived;
        }

        // The TypeDefOrRef coded value (row << 2 | tag) of a TypeSpec's generic definition
        // (GENERICINST CLASS|VALUETYPE TypeDefOrRefEncoded ...), or 0.
        private static int GenericDefinition(byte[] image, int[] layout, int[] heaps, int[] counts, int typeSpec)
        {
            if (typeSpec < 1 || typeSpec > counts[27]) return 0;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 27);
            if (table < 0) return 0;
            int blob = Index(image, (uint)(table + (typeSpec - 1) * layout[3]), layout[3]);
            if (blob < 1 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int at = next[0];
            if (size < 3 || size > limit - at || image[at] != 0x15 || image[at + 1] != 0x12 && image[at + 1] != 0x11) return 0;
            int coded = CompressedUnsigned(image, at + 2, at + size, next);
            if (coded < 0) return 0;
            // TypeDefOrRefEncoded: tag in the low two bits (0 TypeDef, 1 TypeRef, 2 TypeSpec).
            return (coded >> 2) << 2 | coded & 3;
        }

        // Whether a TypeDef of another bundle image names, as its base (or its base's generic definition), the outermost
        // type of a class in `derived`. Unreadable metadata counts as yes.
        private static bool DerivedElsewhere(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts,
            int owner, bool[] derived)
        {
            // The outermost enclosing TypeDef of each derived class: an outside TypeRef names that one first.
            var outer = new bool[counts[2] + 1];
            for (int type = 1; type <= counts[2]; type++)
            {
                if (!derived[type]) continue;
                int top = type;
                for (int depth = 0; depth < 64; depth++)
                {
                    int enclosing = NestedTypes.Enclosing(image, heaps, layout, counts, top);
                    if (enclosing < 0) return true;
                    if (enclosing == 0) break;
                    top = enclosing;
                }
                outer[top] = true;
            }
            var names = new int[2];
            var reference = new int[AssemblyReferences.SymbolWidth];
            for (int other = 0; other < bundle.Count; other++)
            {
                if (other == owner) continue;
                byte[] candidate = bundle.Get(other);
                var candidateLayout = new int[4];
                var candidateHeaps = new int[8];
                if (CompressedTables.FindWithHeaps(candidate, candidateLayout, candidateHeaps) < 0) return true;
                var candidateCounts = new int[45];
                if (MetadataTableRows.ReadCounts(candidate, candidateHeaps[4], candidateHeaps[5], candidateCounts) < 0) return true;
                for (int type = 2; type <= candidateCounts[2]; type++)
                {
                    int extends = ObjectLayouts.TypeDefinitionBase(candidate, candidateHeaps, candidateLayout, type);
                    if (extends < 0) return true;
                    if ((extends & 3) == 2)
                        extends = GenericDefinition(candidate, candidateLayout, candidateHeaps, candidateCounts, extends >> 2);
                    if ((extends & 3) != 1) continue; // only a TypeRef base leaves its own image
                    int found = AssemblyReferences.ReadType(candidate, candidateHeaps, candidateLayout, extends >> 2, reference);
                    if (found == -1) return true;
                    if (found < 0) continue; // a module-scoped TypeRef stays in its own image
                    for (int top = 1; top <= counts[2]; top++)
                    {
                        if (!outer[top] || ObjectLayouts.TypeDefinitionNames(image, heaps, layout, top, names) < 0) continue;
                        if (AssemblyReferences.SameString(image, heaps, names[0], candidate, candidateHeaps, reference[2]) &&
                            AssemblyReferences.SameString(image, heaps, names[1], candidate, candidateHeaps, reference[3]))
                            return true;
                    }
                }
            }
            return false;
        }

        // MethodImpl bodies of a derived class whose declaration is the slot, or a MemberRef with the slot's name.
        private static int AddMethodImpls(byte[] image, int[] layout, int[] heaps, int[] counts, bool[] derived, int slot,
            int name, int[] targets, int count)
        {
            if (counts[25] == 0) return count;
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 25);
            if (table < 0) return -1;
            int classWidth = counts[2] < 65536 ? 2 : 4;
            int methodWidth = MetadataTableRows.MethodRefWidth(counts);
            int width = classWidth + 2 * methodWidth;
            int memberTable = counts[10] == 0 ? 0 : MetadataTableRows.TableStart(heaps, layout, counts, 10);
            int memberWidth = StandaloneSignatures.Width(counts, 10, layout[2], layout[3]);
            int parentWidth = memberWidth - layout[2] - layout[3];
            for (int i = 0; i < counts[25]; i++)
            {
                uint at = (uint)(table + i * width);
                int type = Index(image, at, classWidth);
                if (type < 1 || type > counts[2] || !derived[type]) continue;
                int body = Index(image, at + (uint)classWidth, methodWidth);
                int declaration = Index(image, at + (uint)(classWidth + methodWidth), methodWidth);
                bool names = (declaration & 1) == 0 ? declaration >> 1 == slot :
                    memberTable > 0 && declaration >> 1 >= 1 && declaration >> 1 <= counts[10] &&
                    AssemblyReferences.SameString(image, heaps, name, image, heaps,
                        Index(image, (uint)(memberTable + (declaration / 2 - 1) * memberWidth + parentWidth), layout[2]));
                if (!names) continue;
                if ((body & 1) != 0) return -1; // a body in another module
                count = Add(image, layout, targets, count, body >> 1);
                if (count < 0) return -1;
            }
            return count;
        }

        private static int Index(byte[] image, uint at, int width) => width == 2 ? (int)U16(image, at) : unchecked((int)U32(image, at));

        private static bool SameBlob(byte[] image, int[] heaps, int left, int right)
        {
            if (left == right) return true;
            if (left < 1 || right < 1 || left >= heaps[1] || right >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + left, limit, next);
            int leftAt = next[0];
            if (CompressedUnsigned(image, heaps[0] + right, limit, next) != size || size < 0 ||
                size > limit - leftAt || size > limit - next[0]) return false;
            for (int i = 0; i < size; i++) if (image[leftAt + i] != image[next[0] + i]) return false;
            return true;
        }
    }
}
