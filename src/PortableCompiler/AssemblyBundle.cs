using PeLibrary;

namespace PortableCompiler
{
    internal static class AssemblyBundle
    {
        internal const int ObjectOwner = -1; // Canonical root has no emitted TypeDef slot.
        // Friend access has not been evaluated yet; distinct from every FriendAssemblies.Allows result.
        private const int FriendUnknown = int.MinValue;
        // symbol receives [owner, MethodDef, constructor declaring TypeDef or 0,
        // closed declaring layout or 0, dispatch flags, protected receiver,
        // optional non-constructor instance declaring TypeDef, optional direct primitive receiver].
        // context is the caller's own closed
        // declaring layout, which substitutes VAR in a TypeSpec parent.
        internal static int Resolve(BundleImages bundle, byte[] caller,
            int[] layout, int[] heaps, int owner, int member, int opcode, bool baseCall, int[] objects, int[] symbol, int context, int callerType,
            bool allowVirtual = false, bool valueAddress = false,
            int methodArity = 0, int[] callerMethodArguments = null, int callerReceiver = 0)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            int status = AssemblyReferences.ReadMember(caller, heaps, layout, member, reference, allowClosedParent: true);
            if (status < 0) return status;
            var binding = new int[2];
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            var range = new int[2];
            byte[] target;
            int matched, declaring, closed = 0;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent != 0)
            {
                // The closed layout already proved the definition's identity,
                // type accessibility and argument constraints.
                closed = ManagedReferenceSignatures.ReadInstantiation(bundle, caller, layout, heaps,
                    owner, parent, objects, context, callerMethodArguments);
                if (closed == SignatureTypes.CharacterSpan && opcode == 0x28 && !valueAddress && methodArity == 0)
                    return CompactSpanStatics.Resolve(bundle, caller, layout, heaps, owner, reference, symbol);
                if (closed < ObjectLayouts.FirstClass) return closed < 0 ? closed : -2;
                // A verifier-only key above the class layouts (a value or reference span, decisions 0211 and 0213) has
                // no TypeDef to search. A member no span lowering claimed is unsupported, not malformed: reading the
                // key as a layout would hand MethodRange an arbitrary row (String.JoinCore's span .ctor, #232).
                if (closed - ObjectLayouts.FirstClass >= objects[0]) return -2;
                if (ObjectLayouts.IsInterface(objects, closed) && (opcode != 0x6f || !allowVirtual || methodArity != 0)) return -2;
                // Direct calls to closed value types can carry a managed
                // receiver. The linked signature proves its exact stack type.
                if (ObjectLayouts.IsValueType(objects, closed) && opcode != 0x73 && opcode != 0x28) return -2;
                matched = ObjectLayouts.AssemblyOf(objects, closed);
                declaring = ObjectLayouts.TypeDef(objects, closed);
                target = bundle.Get(matched);
                if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0) return -1;
                status = ObjectLayouts.MethodRange(target, targetHeaps, targetLayout, declaring, range);
                if (status < 0) return status;
            }
            else
            {
                target = ResolveType(bundle, caller, heaps, layout, reference, false,
                    binding, targetLayout, targetHeaps, range);
                matched = binding[0];
                declaring = binding[1];
                if (declaring < 0) return declaring;
            }
            int row = 0;
            int friend = FriendUnknown;
            for (int candidate = range[0]; candidate < range[1]; candidate++)
            {
                int flags = MethodDefinitions.ReadColumn(target, targetLayout, candidate, 2);
                int access = flags & 7;
                // The cheap static and name filters run first, so the friend metadata is read
                // only for a candidate that could actually bind this call.
                bool isStatic = (flags & 0x10) != 0;
                if (isStatic && opcode != 0x28) continue;
                int name = MethodDefinitions.ReadColumn(target, targetLayout, candidate, 3);
                if (!AssemblyReferences.SameString(caller, heaps, reference[4], target, targetHeaps, name))
                    continue;
                // A closed parent in the caller's own assembly may name assembly
                // members and private members of the caller or an enclosing type.
                bool local = closed != 0 && matched == owner &&
                    (access == 3 || access == 5 || access == 1 &&
                        HasPrivateAccess(target, targetHeaps, targetLayout, callerType, declaring));
                // Assembly (internal) and FamORAssem (protected internal) members of another
                // bundle assembly are accessible when it names the caller in InternalsVisibleTo,
                // with the identity rules of decision 0028 (decision 0055). Access through
                // inheritance is checked separately below.
                if (!local && matched >= 0 && matched != owner && (access == 3 || access == 5))
                {
                    if (friend == FriendUnknown)
                    {
                        friend = FriendAccess(target, targetHeaps, targetLayout, caller, heaps, layout);
                    }
                    if (friend < 0) return friend;
                    local = friend != 0;
                }
                // FamANDAssem (`private protected`, 2) is family access restricted to the declaring
                // assembly, e.g. CoreLib's SearchValues<T>() base constructor.
                bool familyAccess = !isStatic && (access == 4 || access == 5 || access == 2 && matched == owner);
                bool family = false;
                int familyReceiver = callerReceiver;
                // Lane C2 (#329): a protected static method is accessible to code of a class derived from its declaring
                // class (ECMA-335 II.10.4.6), with no receiver, as ComponentResourceManager calls CoreLib's
                // ResourceManager.GetNeutralResourcesLanguage. An unregistered or unproven caller stays unresolved.
                bool staticFamily = isStatic && opcode == 0x28 && (access == 4 || access == 5 || access == 2 && matched == owner);
                if (access != 6 && !local && staticFamily)
                {
                    int declaringLayout = closed != 0 ? closed : ObjectLayouts.Find(objects, matched, declaring, new int[0]);
                    if (declaringLayout < ObjectLayouts.FirstClass || !CallerDerivesFrom(objects, owner, callerType, context, declaringLayout))
                        continue;
                    family = true;
                    familyReceiver = 0;
                }
                else if (access != 6 && !local)
                {
                    if (!familyAccess) continue;
                    // A virtual call from its own closed declaring class uses the
                    // same receiver constraint as the ordinary virtual call shape.
                    if (callerReceiver >= ObjectLayouts.FirstClass &&
                        ObjectLayouts.AssemblyOf(objects, callerReceiver) == owner &&
                        ObjectLayouts.TypeDef(objects, callerReceiver) == callerType)
                    {
                        if (opcode == 0x6f && (flags & 0x40) != 0)
                        {
                            // A family virtual is accessible to a class derived from its declaring type, on a
                            // receiver of that class (ECMA-335 II.10.4.6). The MemberRef may name the caller's own
                            // class or the declaring base, as WinForms' Control.GetService<T>() does with
                            // Component::GetService in System.ComponentModel.Primitives. Dispatch then selects the
                            // receiver's override, as for any virtual call.
                            int declaringLayout = closed;
                            if (declaringLayout == 0)
                                declaringLayout = ObjectLayouts.Find(objects, matched, declaring, new int[0]);
                            family = allowVirtual && !ObjectLayouts.IsInterface(objects, callerReceiver) &&
                                (closed == callerReceiver || declaringLayout != 0 &&
                                    ObjectLayouts.Inherits(objects, callerReceiver, declaringLayout));
                        }
                        else if (opcode == 0x28 || opcode == 0x6f)
                        {
                            int declaringLayout = closed;
                            if (declaringLayout == 0)
                                declaringLayout = ObjectLayouts.Find(objects, matched, declaring, new int[0]);
                            // The trusted System.Object has no nominal layout to walk.
                            family = ObjectLayouts.Inherits(objects, callerReceiver, declaringLayout) ||
                                declaringLayout == 0 && !ObjectLayouts.IsValueType(objects, callerReceiver) &&
                                ObjectLayouts.IsCoreObjectType(target, targetHeaps, targetLayout, declaring << 2);
                        }
                    }
                    // A nested class has its enclosing classes' access (ECMA-335 II.10.4.6), so it may use a family
                    // member on a receiver of an enclosing class derived from the declaring type, as WinForms'
                    // Form.ControlCollection.Add reads _owner.DesignMode (Component::get_DesignMode, declared in
                    // System.ComponentModel.Primitives). That enclosing class becomes the receiver type the call
                    // record requires on the stack, exactly as the caller's own class does above.
                    if (!family && !baseCall && (opcode == 0x28 || opcode == 0x6f) &&
                        (opcode == 0x28 || (flags & 0x40) == 0 || allowVirtual))
                    {
                        int declaringLayout = closed;
                        if (declaringLayout == 0)
                            declaringLayout = ObjectLayouts.Find(objects, matched, declaring, new int[0]);
                        int enclosingReceiver = EnclosingFamilyReceiver(caller, heaps, layout, objects, owner, callerType,
                            callerReceiver, declaringLayout);
                        if (enclosingReceiver < 0) return enclosingReceiver;
                        if (enclosingReceiver != 0)
                        {
                            family = true;
                            familyReceiver = enclosingReceiver;
                        }
                    }
                    if (!family && !(baseCall && opcode == 0x28)) continue;
                }
                int signature = MethodDefinitions.ReadColumn(target, targetLayout, candidate, 4);
                int match = methodArity == 0
                    ? BundleSignatures.Match(bundle, caller, layout, heaps, owner, reference[5],
                        target, targetLayout, targetHeaps, matched, signature, false, objects, closed)
                    : GenericMethodSignatures.Match(bundle, caller, layout, heaps, owner, reference[5],
                        target, targetLayout, targetHeaps, matched, signature, methodArity, !isStatic);
                if (match < 0) return match;
                if (match == 0) continue;
                // Bind the declaration. The caller may defer virtual slot
                // selection until it has proved the receiver's type.
                bool constructor = ObjectLayouts.IsConstructor(target, targetHeaps, targetLayout, candidate);
                if (opcode == 0x73)
                {
                    if (!constructor || (flags & 0x1800) != 0x1800) return -2;
                }
                // call .ctor runs a base constructor, or constructs a value on a
                // location's address. The linker then requires a value receiver.
                else if (constructor ? !baseCall && !valueAddress || opcode != 0x28 : access != 6 && !local && !family) return -2;
                if (opcode == 0x6f && (flags & 0x40) != 0 && !allowVirtual) return -2;
                if (row != 0) return -5;
                row = candidate;
                symbol[2] = constructor ? declaring : 0;
                if (symbol.Length > 6 && !isStatic && !constructor) symbol[6] = declaring;
                if (symbol.Length > 7 && opcode == 0x28 && !valueAddress && closed == 0 && !constructor)
                    symbol[7] = PrimitiveReceivers.DirectReceiver(target, targetLayout, targetHeaps, declaring, candidate);
                if (allowVirtual) symbol[4] = flags; // Declaration attributes for deferred call binding.
                if (family && !constructor) symbol[5] = familyReceiver;
            }
            if (row == 0) return -6;
            symbol[0] = matched;
            symbol[1] = row;
            symbol[3] = closed;
            return 0;
        }

        // The layout of the innermost class enclosing the caller (a class layout in the caller's own bundle
        // assembly) that inherits the family member's declaring layout, or 0. Only a caller whose own receiver
        // layout is its non-generic TypeDef qualifies, and only non-generic enclosing classes are found, so a
        // generic nesting stays unresolved rather than guessed. -1 reports malformed nesting metadata.
        private static int EnclosingFamilyReceiver(byte[] caller, int[] heaps, int[] layout, int[] objects, int owner,
            int callerType, int callerReceiver, int declaringLayout)
        {
            if (declaringLayout < ObjectLayouts.FirstClass || callerReceiver < ObjectLayouts.FirstClass ||
                ObjectLayouts.AssemblyOf(objects, callerReceiver) != owner ||
                ObjectLayouts.TypeDef(objects, callerReceiver) != callerType) return 0;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(caller, heaps[4], heaps[5], counts) < 0) return -1;
            int type = callerType;
            for (int depth = 0; depth <= counts[41]; depth++)
            {
                type = NestedTypes.Enclosing(caller, heaps, layout, counts, type);
                if (type <= 0) return type;
                int enclosing = ObjectLayouts.Find(objects, owner, type, new int[0]);
                if (enclosing >= ObjectLayouts.FirstClass && !ObjectLayouts.IsValueType(objects, enclosing) &&
                    !ObjectLayouts.IsInterface(objects, enclosing) &&
                    (enclosing == declaringLayout || ObjectLayouts.Inherits(objects, enclosing, declaringLayout)))
                    return enclosing;
            }
            return -1;
        }

        // The caller's own closed class layout (its generic context, or its non-generic TypeDef) must be
        // the field's declaring layout (a generic class reading its own protected field through a
        // TypeSpec MemberRef) or inherit it. A nested class of a derived type, an unregistered caller,
        // or a value-type caller is not proved, so family access stays -2 there.
        private static bool CallerDerivesFrom(int[] objects, int owner, int callerType, int context, int declaring)
        {
            int callerLayout = context >= ObjectLayouts.FirstClass && ObjectLayouts.AssemblyOf(objects, context) == owner &&
                ObjectLayouts.TypeDef(objects, context) == callerType ? context :
                ObjectLayouts.Find(objects, owner, callerType, new int[0]);
            return callerLayout >= ObjectLayouts.FirstClass && !ObjectLayouts.IsValueType(objects, callerLayout) &&
                (callerLayout == declaring || ObjectLayouts.Inherits(objects, callerLayout, declaring));
        }

        internal static int ResolveField(BundleImages bundle, byte[] caller,
            int[] layout, int[] heaps, int owner, int member, bool write, bool staticField, int[] objects, int[] globals, int[] field, int context, int callerType, int[] methodArguments = null, bool constructorFieldWrite = false,
            bool callerInitializer = false)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            int status = AssemblyReferences.ReadMember(caller, heaps, layout, member, reference, allowClosedParent: true);
            if (status < 0) return status;
            var binding = new int[2];
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            var range = new int[2];
            byte[] target;
            int matched, declaringType, type = 0;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent != 0)
            {
                type = ManagedReferenceSignatures.ReadInstantiation(bundle, caller, layout, heaps,
                    owner, parent, objects, context, methodArguments);
                if (type < ObjectLayouts.FirstClass) return type < 0 ? type : -2;
                matched = ObjectLayouts.AssemblyOf(objects, type);
                declaringType = ObjectLayouts.TypeDef(objects, type);
                target = bundle.Get(matched);
                if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0) return -1;
                range[0] = ObjectLayouts.FirstRow(objects, type);
                range[1] = range[0] + ObjectLayouts.DeclaredFieldCount(objects, type);
            }
            else
            {
                target = ResolveType(bundle, caller, heaps, layout, reference, true,
                    binding, targetLayout, targetHeaps, range);
                matched = binding[0];
                declaringType = binding[1];
                if (declaringType < 0) return declaringType;
            }

            int table = AssemblyReferences.FieldTable(target, targetHeaps, targetLayout);
            if (table < 0) return table;
            var definition = new int[3];
            int row = 0, flags = 0;
            int byRefField = 0;
            bool requiresFamily = false;
            for (int candidate = range[0]; candidate < range[1]; candidate++)
            {
                AssemblyReferences.ReadField(target, targetLayout, table, candidate, definition);
                if (!AssemblyReferences.SameString(caller, heaps, reference[4], target, targetHeaps, definition[1]))
                    continue;
                int match = BundleSignatures.Match(bundle, caller, layout, heaps, owner, reference[5],
                    target, targetLayout, targetHeaps, matched, definition[2], true, objects, type);
                if (match < 0) return match;
                // A `ref T` field (ReadOnlySpan<T>._reference, a C# 11 ref field) exists but has no
                // representation, so signatures cannot be compared: that is unsupported, not missing.
                if (match == 0 && BundleSignatures.IsByRefField(target, targetHeaps, definition[2])) byRefField = candidate;
                if (match == 0) continue;
                // Closed parents in the caller's assembly follow the same rule
                // as methods: assembly members and private members of the
                // caller or an enclosing type.
                flags = definition[0];
                int access = flags & 7;
                bool local = parent != 0 && matched == owner &&
                    (access == 3 || access == 5 || access == 1 &&
                        HasPrivateAccess(target, targetHeaps, targetLayout, callerType, declaringType));
                if (!local && matched >= 0 && matched != owner && (access == 3 || access == 5))
                {
                    int friend = FriendAccess(target, targetHeaps, targetLayout, caller, heaps, layout);
                    if (friend < 0) return friend;
                    local = friend != 0;
                }
                // A linked initonly field may be written in a constructor of its own closed declaring type.
                bool initializesReceiver = constructorFieldWrite && type == context &&
                    matched == owner && declaringType == callerType;
                bool initializesStatic = staticField && callerInitializer && type == context &&
                    matched == owner && declaringType == callerType;
                // Family (`protected`, 4), FamORAssem (`protected internal`, 5) and, within its own
                // assembly, FamANDAssem (`private protected`, 2) instance fields are accessible to a
                // class derived from the declaring type (ECMA-335 II.10.4.6, e.g. SafeHandle.handle
                // read by a SafeHandle subclass). Derivation is checked once the declaring layout is
                // known, below.
                bool familyField = !staticField && !local &&
                    (access == 4 || access == 5 || access == 2 && matched == owner);
                if (((flags & 0x10) != 0) != staticField || (access != 6 && !local && !familyField) ||
                    (write && (flags & 0x20) != 0 && !initializesReceiver && !initializesStatic)) return -2;
                if (initializesStatic) write = false;
                if (row != 0) return -5;
                row = candidate;
                requiresFamily = familyField;
            }
            if (row == 0 && byRefField != 0)
            {
                bundle.ByRefFieldCaller = owner;
                bundle.ByRefFieldMember = member;
                bundle.ByRefFieldOwner = matched;
                bundle.ByRefFieldType = declaringType;
                bundle.ByRefFieldRow = byRefField;
                return -2;
            }
            if (row == 0) return -6;
            if (staticField)
                return StaticFields.Bind(bundle, target, targetLayout, targetHeaps, matched, declaringType,
                    row, table, flags, write, objects, globals, field, type);
            if (type == 0) type = ObjectLayouts.Find(objects, matched, declaringType, new int[0]);
            if (type == 0)
                type = BundleLayouts.Register(bundle, target, targetLayout, targetHeaps, matched, declaringType, objects);
            // #380 (as decision 0071 for FieldDefs): a struct reached only through S* has no class layout.
            if (type == -2)
                type = BundleLayouts.RegisterValue(bundle, target, targetLayout, targetHeaps, matched, declaringType, objects);
            if (type < 0) return type;
            if (requiresFamily && !CallerDerivesFrom(objects, owner, callerType, context, type)) return -2;
            int index = ObjectLayouts.FieldOrdinal(objects, type, row);
            // #401: the field matched by name and signature in its declaring type, so the IL is valid.
            // A field the closed layout does not represent (FieldOrdinal -1, as for
            // ProbabilisticWithAsciiCharSearchValues<T>._map) is unsupported (-2), not malformed.
            if (index < 0) return index == -1 ? -2 : index;
            field[0] = index;
            // The receiver layout and value type come from the same owning DLL.
            field[1] = FieldAccess.Encode(type, ObjectLayouts.FieldType(objects, type, row));
            field[2] = row;
            field[3] = flags;
            return 0;
        }

        private static bool HasPrivateAccess(byte[] image, int[] heaps, int[] layout,
            int callerType, int declaringType)
        {
            if (callerType < 1 || declaringType < 1) return false;
            if (callerType == declaringType) return true;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                callerType > counts[2] || declaringType > counts[2]) return false;

            // TypeDef rows here share one module. The enclosing chain must finish
            // at a top-level type within the number of recorded nesting relations.
            bool found = false;
            for (int depth = 0; depth <= counts[41]; depth++)
            {
                callerType = NestedTypes.Enclosing(image, heaps, layout, counts, callerType);
                if (callerType <= 0) return callerType == 0 && found;
                if (callerType == declaringType) found = true;
            }
            return false;
        }

        private static int FriendAccess(byte[] target, int[] targetHeaps, int[] targetLayout,
            byte[] caller, int[] callerHeaps, int[] callerLayout)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(target, targetHeaps[4], targetHeaps[5], counts) < 0) return -1;
            return FriendAssemblies.Allows(target, targetHeaps, targetLayout, counts, caller, callerHeaps, callerLayout);
        }

        internal static int ClassIdentity(BundleImages bundle, byte[] image,
            int[] layout, int[] heaps, int owner, int coded, int[] symbol)
        {
            int row = coded >> 2;
            if (row < 1) return -1;
            if (ObjectLayouts.IsCoreObjectType(image, heaps, layout, coded))
            {
                symbol[0] = ObjectOwner;
                symbol[1] = 0;
                return 0;
            }
            if ((coded & 3) == 0)
            {
                symbol[0] = owner;
                symbol[1] = row;
                return 0;
            }
            if ((coded & 3) != 1 || bundle.Length == 0) return -2;
            var reference = new int[AssemblyReferences.SymbolWidth];
            int status = AssemblyReferences.ReadType(image, heaps, layout, row, reference);
            if (status < 0) return status;
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            byte[] target = ResolveType(bundle, image, heaps, layout, reference, false,
                symbol, targetLayout, targetHeaps, new int[2]);
            if (symbol[1] < 0) return symbol[1];
            if (ObjectLayouts.IsCoreObjectType(target, targetHeaps, targetLayout, symbol[1] << 2))
            {
                symbol[0] = ObjectOwner;
                symbol[1] = 0;
            }
            return 0;
        }

        // Find the final TypeDef. Keep the caller's type/member names and
        // signature fixed while each facade supplies a fresh AssemblyRef.
        // binding carries (owner, TypeDef) on success, or a negative status in slot 1.
        private static byte[] ResolveType(BundleImages bundle, byte[] caller,
            int[] heaps, int[] layout, int[] reference, bool fields, int[] binding, int[] targetLayout,
            int[] targetHeaps, int[] range)
        {
            int owner = FindOwner(bundle, caller, heaps, layout, reference);
            int status = owner;
            for (int hop = 0; owner >= 0 && hop < bundle.Count; hop++)
            {
                status = -1;
                byte[] target = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0) break;
                status = AssemblyReferences.FindType(caller, heaps, layout, reference,
                    target, targetHeaps, targetLayout, range, fields);
                if (status > 0)
                {
                    binding[0] = owner;
                    binding[1] = status;
                    return target;
                }
                if (status != -6) break;

                int forward = TypeForwarders.Find(caller, heaps, reference, target, targetHeaps, targetLayout);
                status = forward;
                if (status < 0) break;
                var next = new int[AssemblyReferences.SymbolWidth];
                status = AssemblyReferences.ReadAssembly(target, targetHeaps, targetLayout, forward, next);
                if (status < 0) break;
                owner = FindOwner(bundle, target, targetHeaps, targetLayout, next);
                // A fixed type name can visit each bundled owner only once.
                status = owner < 0 ? owner : -1;
            }
            binding[1] = status;
            return bundle.Get(0);
        }

        private static int FindOwner(BundleImages bundle, byte[] caller, int[] heaps, int[] layout, int[] reference)
        {
            int[] known = bundle.KnownOwners(caller);
            int row = reference[AssemblyReferences.AssemblyRow];
            int at = OwnerWidth * row;
            if (row > 0 && at + OwnerWidth <= known.Length && known[at] == reference[0] + 1 && SameOwnerKey(known, at, reference))
                return known[at + 6];
            int matched = FindOwnerByMatch(bundle, caller, heaps, layout, reference);
            if (matched >= 0 && row > 0)
            {
                if (at + OwnerWidth > known.Length)
                {
                    var grown = new int[System.Math.Max(at + OwnerWidth, 2 * known.Length)];
                    for (int i = 0; i < known.Length; i++) grown[i] = known[i];
                    known = grown;
                    bundle.SetKnownOwners(caller, known);
                }
                known[at] = reference[0] + 1;
                known[at + 1] = reference[1];
                known[at + 2] = reference[AssemblyReferences.FullKey];
                known[at + 3] = reference[AssemblyReferences.KeyStart];
                known[at + 4] = reference[AssemblyReferences.KeyLength];
                known[at + 5] = 1;
                known[at + 6] = matched;
            }
            return matched;
        }

        // FindOwner's memo, per caller image and AssemblyRef row: [version offset + 1, name, full-key flag, key
        // start, key length, 1, owner]. The match reads only those reference fields and the images, which never
        // change, so a successful match holds for the whole compile; every demand pass asks again. Failures
        // (-1, -4, -5) are not kept: -4 also records the missing reference.
        private const int OwnerWidth = 7;

        private static bool SameOwnerKey(int[] known, int at, int[] reference) =>
            known[at + 1] == reference[1] && known[at + 2] == reference[AssemblyReferences.FullKey] &&
            known[at + 3] == reference[AssemblyReferences.KeyStart] && known[at + 4] == reference[AssemblyReferences.KeyLength] &&
            known[at + 5] == 1;

        private static int FindOwnerByMatch(BundleImages bundle, byte[] caller, int[] heaps, int[] layout, int[] reference)
        {
            int matched = -1;
            var candidateLayout = new int[4];
            var candidateHeaps = new int[8];
            for (int owner = 0; owner < bundle.Count; owner++)
            {
                byte[] candidate = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(candidate, candidateLayout, candidateHeaps) < 0)
                    return -1;
                int match = AssemblyReferences.Matches(caller, heaps, layout, reference, candidate, candidateHeaps, candidateLayout);
                if (match < 0) return match;
                if (match == 0) continue;
                if (matched >= 0) return -5;
                matched = owner;
            }
            if (matched < 0)
            {
                bundle.MissingImage = caller;
                bundle.MissingHeaps = heaps;
                var copy = new int[reference.Length];
                for (int i = 0; i < reference.Length; i++) copy[i] = reference[i];
                bundle.MissingReference = copy;
                return -4;
            }
            return matched;
        }
    }
}
