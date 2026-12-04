using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0188 (#329 swarm G4): Type.IsAssignableFrom(Type) on a runtime descriptor receiver that is not a
    // literal. Stage 231's per-target predicates cover `typeof(X).IsAssignableFrom(t)`; a receiver that is only
    // known at run time (a parameter, a field, the result of GetType) selects its row in a relation table
    // instead. The relation is the same Compare as Stage 231 (identity, Object, linked bases and InterfaceImpl
    // edges), fixed at link time over the reached nominal reference descriptors:
    //
    //   rows    = receivers: nominal reference descriptors without generic arguments (a closed generic target
    //             may need interface variance, which Stage 231 diagnoses as well);
    //   columns = sources: every nominal reference descriptor, closed generics included.
    //
    // Each pair has two bits in a passive data segment, read through a cached char[]: bit 1 = established,
    // bit 0 = assignable. A null argument returns false, as the CLR does. A receiver or argument outside the
    // table (value types, arrays, generic definitions, a real Type subclass instance) and a pair whose negative
    // answer would need an interface map that is not loaded reach `unreachable`: the table never guesses.
    internal sealed partial class RuntimeTypeRelations
    {
        private const int RelationCacheOwner = int.MaxValue - 40;
        internal readonly int[] AssignableFromFixups = new int[1];
        // Decision 0188: Type.IsSubclassOf(Type) uses the same table shape with RuntimeType.IsSubclassOf's relation:
        // a strict walk of the receiver's base classes, and Object for every receiver but Object itself (an
        // interface included, as CoreLib's comment notes). A null argument runs CoreLib's own
        // ArgumentNullException.Throw("type"), as ArgumentNullException.ThrowIfNull(type) does.
        internal readonly int[] SubclassOfFixups = new int[1];
        private int nullFailure = -1;

        internal int BindSubclassFailure(BundleImages bundle, int owner, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions)
        {
            if (nullFailure >= 0) return functions;
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int type = FindTypeDefinition(image, heaps, layout, "System", "ArgumentNullException");
            var range = new int[2];
            if (type <= 0 || MethodRange(image, heaps, layout, type, range) < 0) return -2;
            var cursor = new int[1];
            int row = 0;
            for (int method = range[0]; method < range[1] && row == 0; method++)
            {
                // static void Throw(string paramName)
                if ((MethodDefinitions.ReadColumn(image, layout, method, 2) & 0x10) == 0 ||
                    !ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), "Throw"))
                    continue;
                int end = SignatureReader.ReadStatic(image, heaps, MethodDefinitions.ReadColumn(image, layout, method, 4), 1, cursor);
                if (end >= 0 && SignatureReader.TakeElement(image, cursor, end, SignatureReader.Void) &&
                    SignatureReader.TakeElement(image, cursor, end, 0x0e) && cursor[0] == end) row = method;
            }
            if (row == 0) return -2;
            if (indices[bases[owner] + row] == 0)
            {
                functions = MethodCompiler.Register(bundle, image, layout, heaps, owner, row, 0, owners, rows, contexts,
                    bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
            }
            nullFailure = indices[bases[owner] + row] - 1;
            return functions;
        }

        // (Type receiver, Type argument) -> Boolean. Locals: 2 receiver row, 3 argument column, 4 bit index.
        internal int WriteRelation(BundleImages bundle, byte[] code, int used, int[] objects, int[] globals,
            byte[] literals, int[] literalSize, bool subclass, int hostImports)
        {
            if (subclass && nullFailure < 0) return -2;
            int descriptors = globals[0];
            var rows = new int[descriptors];
            var rowTypes = new int[descriptors];
            var columns = new int[descriptors];
            var columnTypes = new int[descriptors];
            int rowCount = 0, columnCount = 0;
            for (int global = 0; global < descriptors; global++)
            {
                int type = Nominal(bundle, objects, globals, global, false);
                if (type == -1) return -1;
                if (type < 0) continue;
                columns[columnCount] = global;
                columnTypes[columnCount++] = type;
                // IsAssignableFrom: a closed generic target may need variance. IsSubclassOf follows exact bases only.
                if (!subclass && type >= FirstClass && HasArguments(objects, type)) continue;
                rows[rowCount] = global;
                rowTypes[rowCount++] = type;
            }

            if (rowCount == 0 || columnCount == 0)
            {
                // No table: null still answers false; any descriptor is unestablished. No data segment is referenced.
                if (code.Length - used < 16) return -3;
                code[used++] = 0;
                used = NullArgument(code, used, literals, literalSize, subclass, hostImports);
                if (used < 0) return used;
                code[used++] = 0x00; // unreachable
                code[used++] = 0x0b;
                return used;
            }

            // Two bits per pair, little-endian within the char[] the helper reads (bit k is byte k >> 3, bit k & 7).
            long bits = 2L * rowCount * columnCount;
            int bytes = (int)((bits + 15) / 16) * 2;
            int start = literalSize[0] + (literalSize[0] & 1);
            if (bits > int.MaxValue / 2 || literals.Length - start < bytes) return -3;
            for (int i = 0; i < bytes; i++) literals[start + i] = 0;
            int[] proofs = NewProofs(objects);
            for (int row = 0; row < rowCount; row++)
                for (int column = 0; column < columnCount; column++)
                {
                    int answer = subclass ? Subclass(objects, rowTypes[row], columnTypes[column]) :
                        Compare(bundle, objects, columnTypes[column], rowTypes[row], proofs);
                    if (answer < 0) continue; // not established: both bits stay zero
                    int bit = 2 * (row * columnCount + column);
                    literals[start + (bit >> 3)] |= (byte)((answer == 1 ? 3 : 2) << (bit & 7));
                }
            literalSize[0] = start + bytes;
            int cache = StaticFields.Register(globals, RelationCacheOwner, subclass ? 1 : 0, Chars);
            if (cache < 0) return cache;

            if (code.Length - used < 96 + 32 * (rowCount + columnCount)) return -3;
            code[used++] = 1; // one local group: three i32
            code[used++] = 3;
            code[used++] = 0x7f;
            used = NullArgument(code, used, literals, literalSize, subclass, hostImports);
            if (used < 0) return used;
            used = Index(code, used, 0, 2, rows, rowCount);
            used = Index(code, used, 1, 3, columns, columnCount);
            // bit = 2 * (row * columns + column)
            used = Local(code, used, 0x20, 2);
            used = Const(code, used, columnCount);
            code[used++] = 0x6c; // i32.mul
            used = Local(code, used, 0x20, 3);
            code[used++] = 0x6a; // i32.add
            used = Const(code, used, 1);
            code[used++] = 0x74; // i32.shl
            used = Local(code, used, 0x21, 4);
            // The char[] view of the passive segment, created once.
            code[used++] = 0x23; used = WasmBinary.Unsigned(code, used, cache);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x40;
            used = Const(code, used, start);
            used = Const(code, used, bytes / 2);
            code[used++] = 0xfb; code[used++] = 9; code[used++] = 4; code[used++] = 0; // array.new_data $chars $literals
            code[used++] = 0x24; used = WasmBinary.Unsigned(code, used, cache);
            code[used++] = 0x0b;
            // pair = (chars[bit >> 4] >> (bit & 15)) & 3
            code[used++] = 0x23; used = WasmBinary.Unsigned(code, used, cache);
            used = Local(code, used, 0x20, 4);
            used = Const(code, used, 4);
            code[used++] = 0x76; // i32.shr_u
            code[used++] = 0xfb; code[used++] = 13; code[used++] = 4; // array.get_u $chars
            used = Local(code, used, 0x20, 4);
            used = Const(code, used, 15);
            code[used++] = 0x71; // i32.and
            code[used++] = 0x76; // i32.shr_u
            used = Const(code, used, 3);
            code[used++] = 0x71; // i32.and
            used = Local(code, used, 0x22, 4); // local.tee
            used = Const(code, used, 2);
            code[used++] = 0x71; // i32.and
            code[used++] = 0x45; // i32.eqz: the pair is not established
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; // unreachable
            code[used++] = 0x0b;
            used = Local(code, used, 0x20, 4);
            used = Const(code, used, 1);
            code[used++] = 0x71; // i32.and
            code[used++] = 0x0b;
            return used;
        }

        // IsAssignableFrom(null) is false. IsSubclassOf(null) throws CoreLib's ArgumentNullException for "type".
        private int NullArgument(byte[] code, int used, byte[] literals, int[] literalSize, bool subclass, int hostImports)
        {
            if (code.Length - used < 32) return -3;
            used = Local(code, used, 0x20, 1);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x40;
            if (!subclass)
            {
                used = Const(code, used, 0);
                code[used++] = 0x0f; // return
            }
            else
            {
                const string name = "type";
                int start = literalSize[0] + (literalSize[0] & 1);
                if (literals.Length - start < 2 * name.Length) return -3;
                for (int i = 0; i < name.Length; i++)
                {
                    literals[start + 2 * i] = (byte)name[i];
                    literals[start + 2 * i + 1] = 0;
                }
                literalSize[0] = start + 2 * name.Length;
                used = StringWasm.AllocateLiteral(code, used, start, name.Length);
                code[used++] = 0x10; // call ArgumentNullException.Throw(string)
                used = WasmBinary.Unsigned(code, used, hostImports + nullFailure);
                code[used++] = 0x00; // unreachable: Throw does not return
            }
            code[used++] = 0x0b;
            return used;
        }

        // RuntimeType.IsSubclassOf: a strict base-class walk; every type but Object is a subclass of Object.
        private static int Subclass(int[] objects, int receiver, int argument)
        {
            if (argument == ObjectReference) return receiver != ObjectReference ? 1 : 0;
            if (receiver == ObjectReference) return 0;
            for (int type = Parent(objects, receiver), depth = 0; type >= FirstClass && depth < MaxTypeDepth; type = Parent(objects, type), depth++)
                if (type == argument) return 1;
            return 0;
        }

        // Registers the class layout of each reached nominal reference descriptor, as Stage 231 does for its literal
        // operands, so the table's rows and columns include types that are only named by typeof. A descriptor that
        // cannot be a table entry (value type, array, generic definition) is skipped and stays unestablished.
        internal int RegisterDescriptorLayouts(BundleImages bundle, int[] objects, int[] globals)
        {
            for (int global = 0; global < globals[0]; global++)
                if (Nominal(bundle, objects, globals, global, true) == -1) return -1;
            return 0;
        }

        // Sets `target` to the position of the reference in local `reference` among `globals`, trapping when it is
        // none of them (a descriptor outside the table, or a Type subclass instance).
        private static int Index(byte[] code, int used, int reference, int target, int[] globals, int count)
        {
            used = Const(code, used, -1);
            used = Local(code, used, 0x21, target);
            for (int i = 0; i < count; i++)
            {
                used = Local(code, used, 0x20, reference);
                code[used++] = 0x23; used = WasmBinary.Unsigned(code, used, globals[i]);
                code[used++] = 0xd3; // ref.eq
                code[used++] = 0x04; code[used++] = 0x40;
                used = Const(code, used, i);
                used = Local(code, used, 0x21, target);
                code[used++] = 0x0b;
            }
            used = Local(code, used, 0x20, target);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; // unreachable: unestablished descriptor
            code[used++] = 0x0b;
            return used;
        }
    }
}
