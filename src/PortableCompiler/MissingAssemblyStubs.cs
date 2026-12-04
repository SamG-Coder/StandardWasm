using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Issue #299 (opt in): methods whose bodies need an assembly missing from the bundle. The
    // CLR's JIT fails such a method, and the call site throws
    //   System.IO.FileNotFoundException: Could not load file or assembly '<display name>'.
    //   The system cannot find the file specified.
    // on every call; handlers inside the method never run (CLR probes 1-3 on #299). A stub's
    // body is the synthetic sequence ldstr message; ldstr fileName; newobj
    // FileNotFoundException::.ctor(string, string); throw, using the bundled CoreLib's own
    // exception class. Without a bindable CoreLib the located -4 diagnostic remains.
    //
    // Decision 0180 (opt in, Trapping): a method whose compile is a located -2 is stubbed the
    // same way with `ldstr message; newobj InvalidProgramException::.ctor(string); throw`. The
    // message names the method, its assembly and token, and the unsupported site (the located
    // method and IL offset). The CLR throws InvalidProgramException when its JIT cannot compile a
    // method; CoreLib does not catch it as a feature probe, unlike (Platform)NotSupportedException.
    internal sealed class MissingAssemblyStubs
    {
        internal int Count;
        internal int[] Owners = new int[8], Rows = new int[8];
        // Decision 0180: set by CompileBundleTrapping. Traps[i] marks a trap stub; Sites holds its
        // located (bundle index, MethodDef row, IL offset) triple.
        internal bool Trapping;
        // Decision 0180 amendment: the census's discovery mode; any status but -3 becomes a trap.
        internal bool CollectStops;
        internal bool[] Traps = new bool[8];
        // Decision 0196: a trap on a virtual call site (its dispatcher), not on a method. Find skips
        // it, so it never stubs the caller; it shares the ordinal space and the warnings report.
        internal bool[] SiteTraps = new bool[8];
        // Decision 0221: a site trap on one instruction of a compiled method (Instructions[i]). Its method still
        // compiles; the record at the trapped IL offset becomes the trap, so only paths that reach it fail.
        internal bool[] Instructions = new bool[8];
        internal int[] Sites = new int[24];
        // The missing assembly's display name per stub, as UTF-16 code units in one pool.
        internal int[] NameStart = new int[8], NameLength = new int[8];
        internal int[] Units = new int[256];
        internal int UnitCount;

        internal int Find(int owner, int row)
        {
            for (int i = 0; i < Count; i++)
                if (Owners[i] == owner && Rows[i] == row && !SiteTraps[i]) return i;
            return -1;
        }

        // Records the stub for (owner, row) and the display name of bundle's latest missing
        // AssemblyRef. Returns false when that name cannot be formatted exactly (a full public
        // key would need its SHA-1 token), so the caller keeps the strict diagnostic.
        internal bool Add(int owner, int row, BundleImages bundle)
        {
            byte[] image = bundle.MissingImage;
            int[] reference = bundle.MissingReference;
            if (image == null || reference == null || reference[AssemblyReferences.FullKey] != 0) return false;
            Reserve();
            int start = UnitCount;
            int[] heaps = bundle.MissingHeaps;
            // Name
            uint name = (uint)reference[1];
            uint at = (uint)heaps[2] + name;
            while (at < image.Length && image[at] != 0) Append(image[at++]);
            Text(", Version=");
            uint version = (uint)reference[0];
            for (int part = 0; part < 4; part++)
            {
                if (part > 0) Append('.');
                Number((int)U16(image, version + (uint)(2 * part)));
            }
            Text(", Culture=neutral, PublicKeyToken=");
            int keyLength = reference[AssemblyReferences.KeyLength];
            if (keyLength == 0) Text("null");
            else
            {
                const string digits = "0123456789abcdef";
                int key = reference[AssemblyReferences.KeyStart];
                for (int i = 0; i < keyLength; i++)
                {
                    Append(digits[image[key + i] >> 4]);
                    Append(digits[image[key + i] & 15]);
                }
            }
            Owners[Count] = owner;
            Rows[Count] = row;
            NameStart[Count] = start;
            NameLength[Count] = UnitCount - start;
            Count++;
            return true;
        }

        internal bool IsTrap(int stub) => Traps[stub];

        // Decision 0180: records a trap stub for (owner, row), whose compile failed with a located
        // -2 at location, and builds its message. False outside trapping mode, or when the
        // metadata names cannot be read; the caller then keeps the strict diagnostic.
        internal bool AddTrap(int owner, int row, BundleImages bundle, int[] location, int status = -2)
        {
            if (!Trapping || location.Length < CompileLocation.Size) return false;
            Reserve();
            int start = UnitCount;
            Text("StandardWasm cannot compile ");
            if (!MethodName(bundle, owner, row)) { UnitCount = start; return false; }
            int siteOwner = location[0], siteRow = location[1], offset = location[2];
            if (siteOwner >= 0 && siteOwner < bundle.Count && siteRow > 0 && (siteOwner != owner || siteRow != row))
            {
                Text(": its body needs ");
                if (!MethodName(bundle, siteOwner, siteRow)) { UnitCount = start; return false; }
                Text(", which");
            }
            Text(offset >= 0 ? " uses an unsupported operation at IL_" : " is unsupported as a whole");
            if (offset >= 0)
            {
                Hex(offset, 4);
                ByRefFieldDetail(bundle, siteOwner, siteRow, offset);
            }
            Text(" (StandardWasm status ");
            Append('-');
            Number(-status);
            Text("). The method fails on every call.");
            Owners[Count] = owner;
            Rows[Count] = row;
            NameStart[Count] = start;
            NameLength[Count] = UnitCount - start;
            Traps[Count] = true;
            Sites[3 * Count] = siteOwner;
            Sites[3 * Count + 1] = siteRow;
            Sites[3 * Count + 2] = offset;
            Count++;
            return true;
        }

        // Decision 0196: records a trap for the virtual call at (callerOwner, callerRow, offset) to
        // (declaredOwner, declaredRow), whose dispatch failed with a located -2. Returns the trap's
        // ordinal (index + 1), the existing one for the same call site, or 0 when not trapping.
        // Lane A (#232): `receiverOwner`/`receiverTypeRow` name the first receiver type whose case failed, when the failure
        // is per receiver, so a later run's report says which class to fix ("…, first 'NS.Type' (Assembly, TypeDef …)").
        internal int AddSiteTrap(BundleImages bundle, int callerOwner, int callerRow, int offset, int declaredOwner, int declaredRow,
            int receiverOwner = -1, int receiverTypeRow = 0, int category = 0)
        {
            if (!Trapping) return 0;
            for (int i = 0; i < Count; i++)
                if (SiteTraps[i] && Owners[i] == callerOwner && Rows[i] == callerRow && Sites[3 * i + 2] == offset) return i + 1;
            Reserve();
            int start = UnitCount;
            Text("StandardWasm cannot dispatch the virtual call to ");
            int named = UnitCount;
            if (!MethodName(bundle, declaredOwner, declaredRow)) { UnitCount = named; Text("a virtual method"); }
            Text(offset >= 0 ? " at IL_" : " in ");
            if (offset >= 0) { Hex(offset, 4); Text(" of "); }
            if (!MethodName(bundle, callerOwner, callerRow)) { UnitCount = start; return 0; }
            Text(" for some receiver types");
            if (category != 0) { Text(": "); Text(SiteTrapKinds.Text(category)); }
            if (receiverOwner >= 0 && receiverTypeRow > 0)
            {
                int beforeReceiver = UnitCount;
                Text(", first ");
                if (!TypeName(bundle, receiverOwner, receiverTypeRow)) UnitCount = beforeReceiver;
            }
            Text(" (StandardWasm status -2). The call fails when it reaches one.");
            Owners[Count] = callerOwner;
            Rows[Count] = callerRow;
            NameStart[Count] = start;
            NameLength[Count] = UnitCount - start;
            Traps[Count] = true;
            SiteTraps[Count] = true;
            Sites[3 * Count] = callerOwner;
            Sites[3 * Count + 1] = callerRow;
            Sites[3 * Count + 2] = offset;
            Count++;
            return Count;
        }

        // Decision 0221 amendment (C3b's measurement, #232): instruction traps let trapped methods compile their other paths,
        // which made the WinForms trapping build reach about 741 more methods (2,974 s instead of 237 s). They are opt-in:
        // only methods on this list take them; every other method keeps decision 0180's whole-method trap, so reach is as
        // before. Layout: [count, then (bundle index, MethodDef row) pairs]; count -1 allows every method; null allows none.
        internal int[] InstructionMethods;

        internal bool AllowsInstructionTraps(int owner, int row)
        {
            int[] list = InstructionMethods;
            if (list == null || list.Length == 0) return false;
            if (list[0] == -1) return true;
            for (int i = 0; i < list[0] && 2 + 2 * i < list.Length; i++)
                if (list[1 + 2 * i] == owner && list[2 + 2 * i] == row) return true;
            return false;
        }

        // Decision 0221: the most instruction traps one method takes before it falls back to a method trap.
        internal const int MaxInstructionTraps = 16;

        // Decision 0221: records an instruction trap at IL offset of (owner, row), whose compile failed with a located
        // -2 there. Returns the trap's ordinal (index + 1), or 0 when not trapping, already trapped at that offset,
        // over the method's limit, or when the name cannot be read: the caller then traps the whole method.
        internal int AddInstructionTrap(BundleImages bundle, int owner, int row, int offset)
        {
            if (!Trapping || offset < 0) return 0;
            int existing = 0;
            for (int i = 0; i < Count; i++)
            {
                if (!Instructions[i] || Owners[i] != owner || Rows[i] != row) continue;
                if (Sites[3 * i + 2] == offset) return 0;
                existing++;
            }
            if (existing >= MaxInstructionTraps) return 0;
            Reserve();
            int start = UnitCount;
            Text(InstructionTrapPrefix);
            Hex(offset, 4);
            Text(" of ");
            if (!MethodName(bundle, owner, row)) { UnitCount = start; return 0; }
            Text(", an unsupported operation (StandardWasm status -2). The method runs until it reaches that instruction.");
            Owners[Count] = owner;
            Rows[Count] = row;
            NameStart[Count] = start;
            NameLength[Count] = UnitCount - start;
            Traps[Count] = true;
            SiteTraps[Count] = true;
            Instructions[Count] = true;
            Sites[3 * Count] = owner;
            Sites[3 * Count + 1] = row;
            Sites[3 * Count + 2] = offset;
            Count++;
            return Count;
        }

        // Lane C2 (#329): a located run-time check inside a compiled instruction, such as BufferScope<char>'s pin trapping on an
        // array-backed buffer (NativeSpanPins.CheckedReference). The instruction stays compiled; only the failing case traps,
        // naming this ordinal in "\0trapMethod". Reported like an instruction trap (same prefix, kind "instruction"), but
        // never rewritten into the records. Returns the ordinal, the existing one for the same site, or 0 when not trapping.
        internal int AddCheckTrap(BundleImages bundle, int owner, int row, int offset, string detail)
        {
            if (!Trapping || offset < 0) return 0;
            for (int i = 0; i < Count; i++)
                if (SiteTraps[i] && !Instructions[i] && Owners[i] == owner && Rows[i] == row && Sites[3 * i + 2] == offset &&
                    Sites[3 * i] == owner && Sites[3 * i + 1] == row) return i + 1;
            Reserve();
            int start = UnitCount;
            Text(InstructionTrapPrefix);
            Hex(offset, 4);
            Text(" of ");
            if (!MethodName(bundle, owner, row)) { UnitCount = start; return 0; }
            Text(": ");
            Text(detail);
            Text(" (StandardWasm status -2).");
            Owners[Count] = owner;
            Rows[Count] = row;
            NameStart[Count] = start;
            NameLength[Count] = UnitCount - start;
            Traps[Count] = true;
            SiteTraps[Count] = true;
            Sites[3 * Count] = owner;
            Sites[3 * Count + 1] = row;
            Sites[3 * Count + 2] = offset;
            Count++;
            return Count;
        }

        // Every instruction trap message starts with this; the census reports such traps as kind "instruction".
        internal const string InstructionTrapPrefix = "StandardWasm traps at IL_";

        // Decision 0221: the first IL offset of (owner, row)'s instruction traps, or -1.
        internal int FirstInstructionTrap(int owner, int row)
        {
            for (int i = 0; i < Count; i++)
                if (Instructions[i] && Owners[i] == owner && Rows[i] == row) return Sites[3 * i + 2];
            return -1;
        }

        // Decision 0221: rewrites each instruction trap of (owner, row) into its record. False when one has no
        // instruction record there; the caller then traps the whole method.
        internal bool ApplyInstructionTraps(int owner, int row, int[] records, int trapGlobal, int[] clauses)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!Instructions[i] || Owners[i] != owner || Rows[i] != row) continue;
                int slot = Sites[3 * i + 2] * BranchIl.Width;
                if (slot < 0 || slot >= records.Length || records[slot] == 0) return false;
                PlatformExceptionThrows.InstructionTrap(records, slot, i + 1, trapGlobal);
            }
            // After every trap is placed: a later trap's record may lie in an earlier trap's dead range.
            for (int i = 0; i < Count; i++)
                if (Instructions[i] && Owners[i] == owner && Rows[i] == row)
                    PlatformExceptionThrows.ClearUnreachableAfter(records, Sites[3 * i + 2] * BranchIl.Width, clauses);
            return true;
        }

        // Decision 0221: withdraws (owner, row)'s instruction traps before the method falls back to a method trap.
        // Entries recorded while retrying that method are the newest and are removed. Older ones (an earlier pass, or
        // another instantiation of the same generic MethodDef) keep their ordinals, which are positional, but stop
        // applying, and their message says so; their method's own trap then fires instead.
        internal void RemoveInstructionTraps(BundleImages bundle, int owner, int row)
        {
            while (Count > 0 && Instructions[Count - 1] && Owners[Count - 1] == owner && Rows[Count - 1] == row)
            {
                Count--;
                UnitCount = NameStart[Count];
                Traps[Count] = false;
                SiteTraps[Count] = false;
                Instructions[Count] = false;
            }
            for (int i = 0; i < Count; i++)
            {
                if (!Instructions[i] || Owners[i] != owner || Rows[i] != row) continue;
                Instructions[i] = false;
                int start = UnitCount;
                Text(WithdrawnTrapPrefix);
                Hex(Sites[3 * i + 2], 4);
                Text(" of ");
                if (!MethodName(bundle, owner, row)) { UnitCount = start; Text(WithdrawnTrapPrefix); Hex(Sites[3 * i + 2], 4); }
                Text(": the whole method traps instead.");
                NameStart[i] = start;
                NameLength[i] = UnitCount - start;
            }
        }

        // A withdrawn instruction trap's message; the census reports such entries as kind "withdrawn".
        internal const string WithdrawnTrapPrefix = "StandardWasm withdrew the instruction trap at IL_";

        internal bool HasInstructionTraps(int owner, int row) => FirstInstructionTrap(owner, row) >= 0;

        // Decision 0196: records a trap for a class layout (owner, typeRow) that the module's GetType() table
        // cannot give a runtime type identity. Returns the trap's ordinal, the existing one for the same
        // type, or 0 when not trapping. Reported with method row 0 and site (owner, typeRow, -1).
        // A layout with no TypeDef behind it (typeRow < 1: an object array or another compiler-made
        // layout) is named by its layout number and kind, and its site row is -layout.
        // elementOwner/elementRow: an object array's element class, when it has a TypeDef (else -1, 0).
        internal int AddTypeTrap(BundleImages bundle, int owner, int typeRow, int layout = 0, bool objectArray = false,
            int elementOwner = -1, int elementRow = 0)
        {
            if (!Trapping) return 0;
            int key = typeRow > 0 ? typeRow : -layout;
            for (int i = 0; i < Count; i++)
                if (SiteTraps[i] && Rows[i] == 0 && Sites[3 * i + 1] == key && (typeRow < 1 || Owners[i] == owner)) return i + 1;
            Reserve();
            int start = UnitCount;
            Text("StandardWasm cannot give ");
            if (typeRow < 1)
            {
                Text(objectArray ? "an object array (compiler layout " : "a compiler-made layout (");
                Number(layout);
                if (objectArray && elementRow > 0)
                {
                    int named = UnitCount;
                    Text(", elements ");
                    if (!TypeName(bundle, elementOwner, elementRow)) UnitCount = named;
                }
                Append(')');
            }
            else if (!TypeName(bundle, owner, typeRow))
            {
                // #232 (swarm G1): a definition whose name the formatter can't write (the combined run at bcacd393) still
                // gets its trap, named by its assembly, TypeDef row and compiler layout. Returning 0 here left the build
                // with an unlocated -2 from the GetType() table.
                UnitCount = start;
                Text("StandardWasm cannot give the type at TypeDef row ");
                Number(typeRow);
                Text(" of assembly ");
                Number(owner);
                Text(" (compiler layout ");
                Number(layout);
                Append(')');
            }
            Text(" a runtime type identity (StandardWasm status -2). GetType() on such an object fails.");
            Owners[Count] = owner;
            Rows[Count] = 0;
            NameStart[Count] = start;
            NameLength[Count] = UnitCount - start;
            Traps[Count] = true;
            SiteTraps[Count] = true;
            Sites[3 * Count] = owner;
            Sites[3 * Count + 1] = key;
            Sites[3 * Count + 2] = -1;
            Count++;
            return Count;
        }

        // Decision 0196: records a trap for a runtime type descriptor whose Type.FullName the type-name table
        // cannot format (a generic type, decision 0110). literals[start, end) holds its UTF-16 display
        // name. Reported with method row 0 and site (owner, -1 - descriptor, -1). Returns the trap's ordinal, or 0
        // when not trapping.
        internal int AddNameTrap(int owner, int descriptor, byte[] literals, int start, int end, string member = "FullName")
        {
            if (!Trapping) return 0;
            Reserve();
            int begin = UnitCount;
            Text("StandardWasm cannot format the ");
            Text(member);
            Text(" of the generic type '");
            for (int at = start; at + 1 < end; at += 2)
            {
                int unit = literals[at] | literals[at + 1] << 8;
                Append(unit < 0x20 || unit >= 0x7f ? '?' : unit);
            }
            Text("' (StandardWasm status -2). Type.");
            Text(member);
            Text(" on it fails.");
            Owners[Count] = owner;
            Rows[Count] = 0;
            NameStart[Count] = begin;
            NameLength[Count] = UnitCount - begin;
            Traps[Count] = true;
            SiteTraps[Count] = true;
            Sites[3 * Count] = owner;
            Sites[3 * Count + 1] = -1 - descriptor;
            Sites[3 * Count + 2] = -1;
            Count++;
            return Count;
        }

        // Appends `'Namespace.Type' (Assembly, TypeDef 0x02xxxxxx)`.
        private bool TypeName(BundleImages bundle, int owner, int typeRow)
        {
            if (owner < 0 || owner >= bundle.Count) return false;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            var names = new int[2];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0 || typeRow < 1 ||
                ObjectLayouts.TypeDefinitionNames(image, heaps, layout, typeRow, names) < 0) return false;
            Append('\'');
            int before = UnitCount;
            if (!AppendName(image, heaps, names[1])) return false;
            if (UnitCount != before) Append('.');
            if (!AppendName(image, heaps, names[0])) return false;
            Text("' (");
            int assembly = AssemblyDefinitionRecord.Find(image, heaps, layout, new int[45]);
            if (assembly < 0 || !AppendName(image, heaps, AssemblyDefinitionRecord.NameIndex(image, layout, (uint)assembly)))
                return false;
            Text(", TypeDef 0x");
            Hex(0x02000000 | typeRow, 8);
            Append(')');
            return true;
        }

        // Stage 903 (coordinator: a trap on GenericEqualityComparer`1::Equals was really GenericEqualityComparer<nuint>):
        // the method being compiled, with its closed declaring type and method arguments, so a trap that names it names
        // the instantiation. MethodCompiler sets it before recording the method's own trap.
        private int[] nameObjects, nameArguments;
        private int nameOwner = -1, nameRow, nameContext;

        internal void NameInstantiation(int[] objects, int owner, int row, int context, int[] methodArguments)
        {
            nameObjects = objects;
            nameOwner = owner;
            nameRow = row;
            nameContext = context;
            nameArguments = methodArguments;
        }

        // Appends `'Namespace.Type::Method' (Assembly, MethodDef 0x06xxxxxx)`. For the instantiation being compiled
        // (NameInstantiation), the type and method carry their arguments: `'NS.Type`1<System.UIntPtr>::M<System.Int32>'`.
        private bool MethodName(BundleImages bundle, int owner, int row)
        {
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            var counts = new int[45];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0 ||
                MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 || row < 1 || row > counts[6]) return false;
            int type = ObjectLayouts.Owner(image, heaps, layout, row, false);
            var names = new int[2];
            if (type < 1 || ObjectLayouts.TypeDefinitionNames(image, heaps, layout, type, names) < 0) return false;
            Append('\'');
            int before = UnitCount;
            if (!AppendName(image, heaps, names[1])) return false;
            if (UnitCount != before) Append('.');
            if (!AppendName(image, heaps, names[0])) return false;
            bool instance = owner == nameOwner && row == nameRow && nameObjects != null;
            int context = nameContext < 0 ? ~nameContext : nameContext;
            if (instance && context >= ObjectLayouts.FirstClass && context - ObjectLayouts.FirstClass < nameObjects[0] &&
                ObjectLayouts.HasArguments(nameObjects, context))
                AppendArguments(bundle, nameObjects, context, null, 0);
            Text("::");
            if (!AppendName(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 3))) return false;
            if (instance && nameArguments != null && nameArguments.Length != 0)
                AppendArguments(bundle, nameObjects, 0, nameArguments, 0);
            Text("' (");
            int assembly = AssemblyDefinitionRecord.Find(image, heaps, layout, new int[45]);
            if (assembly < 0 || !AppendName(image, heaps, AssemblyDefinitionRecord.NameIndex(image, layout, (uint)assembly)))
                return false;
            Text(", MethodDef 0x");
            Hex(0x06000000 | row, 8);
            Append(')');
            return true;
        }

        // `<A, B>`: the type arguments of closed layout `type`, or `arguments` when it is not null.
        private void AppendArguments(BundleImages bundle, int[] objects, int type, int[] arguments, int depth)
        {
            int count = arguments != null ? arguments.Length : ObjectLayouts.ArgumentCount(objects, type);
            Append('<');
            for (int i = 0; i < count; i++)
            {
                if (i != 0) Text(", ");
                AppendTypeKey(bundle, objects, arguments != null ? arguments[i] : ObjectLayouts.Argument(objects, type, i), depth + 1);
            }
            Append('>');
        }

        // A compiler type key as its CLR name: primitives, String and Object, enums, class and value layouts (with their
        // own arguments), and arrays; anything else is `?`.
        private void AppendTypeKey(BundleImages bundle, int[] objects, int key, int depth)
        {
            if (depth > 4) { Text("..."); return; }
            if (GenericScalar.IsScalar(key))
            {
                Text(ScalarName(GenericScalar.Element(key)));
                return;
            }
            if (key == SignatureTypes.String) { Text("System.String"); return; }
            if (key == ObjectLayouts.ObjectReference) { Text("System.Object"); return; }
            var identity = new int[2];
            if (ObjectLayouts.IsEnumKey(key))
            {
                ObjectLayouts.EnumIdentity(objects, key, identity);
                if (!TypeDefinitionText(bundle, identity[0], identity[1])) Text("?");
                return;
            }
            if (key < ObjectLayouts.FirstClass || key - ObjectLayouts.FirstClass >= objects[0]) { Text("?"); return; }
            int element = ObjectLayouts.ArrayElementKey(objects, key);
            if (element != 0)
            {
                AppendTypeKey(bundle, objects, element, depth + 1);
                Text("[]");
                return;
            }
            if (!TypeDefinitionText(bundle, ObjectLayouts.AssemblyOf(objects, key), ObjectLayouts.TypeDef(objects, key))) { Text("?"); return; }
            if (ObjectLayouts.HasArguments(objects, key)) AppendArguments(bundle, objects, key, null, depth);
        }

        // `Namespace.Name` of a TypeDef, or false when it cannot be read.
        private bool TypeDefinitionText(BundleImages bundle, int owner, int typeRow)
        {
            if (owner < 0 || owner >= bundle.Count || typeRow < 1) return false;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            var names = new int[2];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0 ||
                ObjectLayouts.TypeDefinitionNames(image, heaps, layout, typeRow, names) < 0) return false;
            int before = UnitCount;
            if (!AppendName(image, heaps, names[1])) return false;
            if (UnitCount != before) Append('.');
            return AppendName(image, heaps, names[0]);
        }

        private static string ScalarName(int element)
        {
            switch (element)
            {
                case 0x02: return "System.Boolean";
                case 0x03: return "System.Char";
                case 0x04: return "System.SByte";
                case 0x05: return "System.Byte";
                case 0x06: return "System.Int16";
                case 0x07: return "System.UInt16";
                case 0x08: return "System.Int32";
                case 0x09: return "System.UInt32";
                case 0x0a: return "System.Int64";
                case 0x0b: return "System.UInt64";
                case 0x0c: return "System.Single";
                case 0x0d: return "System.Double";
                case 0x18: return "System.IntPtr";
                case 0x19: return "System.UIntPtr";
                default: return "?";
            }
        }

        // Stage 620: when the site is a ldfld, ldflda or stfld of the field reference that ResolveField
        // refused as a byref field (`ref T`, such as ReadOnlySpan<T>._reference), names that field. The
        // record must match the site exactly, so it never describes a different failure. Nothing is
        // appended when the site or the names cannot be read.
        private void ByRefFieldDetail(BundleImages bundle, int siteOwner, int siteRow, int offset)
        {
            if (bundle.ByRefFieldCaller < 0 || bundle.ByRefFieldCaller != siteOwner || siteOwner >= bundle.Count) return;
            byte[] image = bundle.Get(siteOwner);
            var layout = new int[4];
            var heaps = new int[8];
            var body = new int[6];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0 ||
                MethodBodies.Read(image, (uint)MethodDefinitions.ReadColumn(image, layout, siteRow, 0), body) != 0 ||
                offset + 5 > body[1]) return;
            int at = body[0] + offset, opcode = image[at];
            if (opcode != 0x7b && opcode != 0x7c && opcode != 0x7d) return;
            if (U32(image, (uint)at + 1) != (0x0a000000u | (uint)bundle.ByRefFieldMember)) return;
            if (bundle.ByRefFieldOwner < 0 || bundle.ByRefFieldOwner >= bundle.Count) return;
            byte[] target = bundle.Get(bundle.ByRefFieldOwner);
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            var names = new int[2];
            var field = new int[3];
            if (CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps) < 0 ||
                ObjectLayouts.TypeDefinitionNames(target, targetHeaps, targetLayout, bundle.ByRefFieldType, names) < 0) return;
            int table = AssemblyReferences.FieldTable(target, targetHeaps, targetLayout);
            if (table < 0) return;
            AssemblyReferences.ReadField(target, targetLayout, table, bundle.ByRefFieldRow, field);
            int start = UnitCount;
            Text(": '");
            int before = UnitCount;
            bool named = AppendName(target, targetHeaps, names[1]);
            if (named && UnitCount != before) Append('.');
            named = named && AppendName(target, targetHeaps, names[0]);
            if (named) Text("::");
            named = named && AppendName(target, targetHeaps, field[1]);
            if (!named) { UnitCount = start; return; }
            Text("' is a byref field (ref T), which StandardWasm does not represent");
        }

        // Appends the #Strings entry at index, ASCII only (metadata names in these messages).
        private bool AppendName(byte[] image, int[] heaps, int index)
        {
            if (index < 0 || index >= heaps[3]) return false;
            int at = heaps[2] + index, limit = heaps[2] + heaps[3];
            for (; at < limit && image[at] != 0; at++)
            {
                if (image[at] >= 0x80) return false;
                Append(image[at]);
            }
            return at < limit;
        }

        private void Hex(int value, int digits)
        {
            const string hex = "0123456789ABCDEF";
            for (int shift = 4 * (digits - 1); shift >= 0; shift -= 4) Append(hex[(value >> shift) & 15]);
        }

        // Writes a trap stub's message into the module literal pool. Returns the code-unit count, or -3.
        internal int WriteTrapLiteral(int stub, byte[] literals, int start)
        {
            int length = NameLength[stub];
            if (start < 0 || length > (literals.Length - start) / 2) return -3;
            int used = start;
            for (int i = 0; i < length; i++) used = WriteUnit(literals, used, Units[NameStart[stub] + i]);
            return length;
        }

        private void Reserve()
        {
            if (Count < Owners.Length) return;
            Owners = Grow(Owners); Rows = Grow(Rows); NameStart = Grow(NameStart); NameLength = Grow(NameLength);
            var traps = new bool[Traps.Length * 2];
            var siteTraps = new bool[Traps.Length * 2];
            var instructions = new bool[Traps.Length * 2];
            for (int i = 0; i < Traps.Length; i++) { traps[i] = Traps[i]; siteTraps[i] = SiteTraps[i]; instructions[i] = Instructions[i]; }
            Traps = traps;
            SiteTraps = siteTraps;
            Instructions = instructions;
            Sites = Grow(Sites);
        }

        // Writes the CLR's message (prefix + name + suffix) or only the name (the FileName
        // argument) into the module literal pool. Returns the code-unit count, or -3.
        internal int WriteLiteral(int stub, bool message, byte[] literals, int start)
        {
            const string prefix = "Could not load file or assembly '";
            const string suffix = "'. The system cannot find the file specified.";
            int length = NameLength[stub] + (message ? prefix.Length + suffix.Length : 0);
            if (start < 0 || length > (literals.Length - start) / 2) return -3;
            int used = start;
            if (message)
                for (int i = 0; i < prefix.Length; i++) used = WriteUnit(literals, used, prefix[i]);
            for (int i = 0; i < NameLength[stub]; i++) used = WriteUnit(literals, used, Units[NameStart[stub] + i]);
            if (message)
                for (int i = 0; i < suffix.Length; i++) used = WriteUnit(literals, used, suffix[i]);
            return length;
        }

        // The bundle index and MethodDef row of CoreLib's FileNotFoundException(string, string),
        // or (-1, 0) when the bundle has no such CoreLib.
        internal static int FindConstructor(BundleImages bundle, int[] found) =>
            FindConstructor(bundle, found, "System.IO", "FileNotFoundException", 2);

        // Decision 0180: CoreLib's InvalidProgramException(string), or (-1, 0).
        internal static int FindTrapConstructor(BundleImages bundle, int[] found) =>
            FindConstructor(bundle, found, "System", "InvalidProgramException", 1);

        // CoreLib's `instance void .ctor(string[, string])` of the named exception, by string arity.
        private static int FindConstructor(BundleImages bundle, int[] found, string space, string name, int strings)
        {
            found[0] = -1;
            found[1] = 0;
            for (int owner = 0; owner < bundle.Count; owner++)
            {
                // Fresh tables per image: ReadCounts leaves absent tables untouched, so counts
                // reused from a previous image would misidentify the CoreLib definition.
                var layout = new int[4];
                var heaps = new int[8];
                var counts = new int[45];
                byte[] image = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
                if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) continue;
                int type = ObjectLayouts.FindTypeDefinition(image, heaps, layout, space, name);
                if (type == 0) return 0;
                var range = new int[2];
                if (ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
                for (int method = range[0]; method < range[1]; method++)
                {
                    if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), ".ctor")) continue;
                    // instance void .ctor(string message[, string fileName])
                    int blob = MethodDefinitions.ReadColumn(image, layout, method, 4);
                    if (blob <= 0 || blob >= heaps[1]) continue;
                    int at = heaps[0] + blob;
                    if (image[at] == 3 + strings && image[at + 1] == 0x20 && image[at + 2] == strings && image[at + 3] == 1 &&
                        image[at + 4] == 0x0e && (strings == 1 || image[at + 5] == 0x0e))
                    {
                        found[0] = owner;
                        found[1] = method;
                        return 0;
                    }
                }
                return 0;
            }
            return 0;
        }

        // Leave a non-instruction slot after each string load for its
        // intern-cache index, just as the operand bytes do for ordinary IL.
        internal static void Records(int[] records, int constructor)
        {
            int w = BranchIl.Width;
            records[0] = BranchIl.LoadString;
            records[2] = 2;
            records[2 * w] = BranchIl.LoadString;
            records[2 * w + 2] = 4;
            records[4 * w] = BranchIl.NewObject;
            records[4 * w + 1] = constructor;
            records[4 * w + 2] = 5;
            records[5 * w] = BranchIl.ThrowNull;
            records[5 * w + 2] = 6;
        }

        // Decision 0180: the module global, exported as "\0trapMethod", that each trap stub sets to its
        // trap's ordinal + 1 before it throws. The host reads it to name the trap a run hit last;
        // zero means no trap fired.
        internal const int TrapOwner = int.MaxValue - 5;
        internal const string TrapExportName = "\0trapMethod";

        internal static int TrapGlobal(int[] globals)
        {
            for (int index = 0; index < globals[0]; index++)
                if (StaticFields.Owner(globals, index) == TrapOwner) return index;
            return -1;
        }

        internal static int TrapExportBytes(int global) =>
            WasmBinary.UnsignedSize(TrapExportName.Length) + TrapExportName.Length + 1 + WasmBinary.UnsignedSize(global);

        internal static int WriteTrapExport(byte[] output, int cursor, int global)
        {
            cursor = WasmBinary.Unsigned(output, cursor, TrapExportName.Length);
            for (int i = 0; i < TrapExportName.Length; i++) output[cursor++] = (byte)TrapExportName[i];
            output[cursor++] = 3; // global
            return WasmBinary.Unsigned(output, cursor, global);
        }

        // Decision 0180: ldc.i4 ordinal + 1; stsfld trap global; ldstr message;
        // newobj InvalidProgramException::.ctor(string); throw.
        internal static void TrapRecords(int[] records, int constructor, int ordinal, int global)
        {
            int w = BranchIl.Width;
            records[0] = BranchIl.Constant;
            records[1] = ordinal + 1;
            records[2] = 1;
            records[w] = BranchIl.StoreStaticField;
            records[w + 1] = global;
            records[w + 2] = 2;
            records[w + 3] = SignatureTypes.I32;
            records[2 * w] = BranchIl.LoadString;
            records[2 * w + 2] = 4;
            records[4 * w] = BranchIl.NewObject;
            records[4 * w + 1] = constructor;
            records[4 * w + 2] = 5;
            records[5 * w] = BranchIl.ThrowNull;
            records[5 * w + 2] = 6;
        }

        private void Text(string text)
        {
            for (int i = 0; i < text.Length; i++) Append(text[i]);
        }

        private void Number(int value)
        {
            if (value >= 10) Number(value / 10);
            Append('0' + value % 10);
        }

        private void Append(int unit)
        {
            if (UnitCount == Units.Length) Units = Grow(Units);
            Units[UnitCount++] = unit;
        }

        private static int WriteUnit(byte[] literals, int used, int unit)
        {
            literals[used] = (byte)unit;
            literals[used + 1] = (byte)(unit >> 8);
            return used + 2;
        }

        private static int[] Grow(int[] values)
        {
            var grown = new int[values.Length * 2];
            for (int i = 0; i < values.Length; i++) grown[i] = values[i];
            return grown;
        }
    }
}
