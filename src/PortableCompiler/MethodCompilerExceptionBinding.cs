using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // MethodCompiler, exception binding: the CoreLib exception objects that type-initializer failures (#170),
    // fixed runtime failures and bound catch handlers (Stage 155, decision 0082) need at link time.
    internal static partial class MethodCompiler
    {
        // Issue #170: binds CoreLib's internal TypeInitializationException(string, string, Exception)
        // for the initializer `source`, writes its type-name and message literals, and registers the
        // global that records the failure. failure[FailureCache] stays 0 (no wrapping, the trap
        // remains) only when the bundle has no CoreLib TypeInitializationException constructor.
        // Anything else that prevents wrapping is a diagnostic, never a silent trap.
        private static int BindInitializerFailure(BundleImages bundle, byte[] image, int[] heaps, int[] layout, int owner,
            int source, int context, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets,
            int[] signatures, int[] objects, int functions, int[] globals, byte[] literals, int[] literalSize, int[] failure)
        {
            var found = new int[2];
            if (InitializerFailures.FindConstructor(bundle, found) < 0) return -1;
            if (found[0] < 0) return functions;
            int typeRow = ObjectLayouts.Owner(image, heaps, layout, source, false);
            if (typeRow < 1) return -1;
            int nameStart = literalSize[0];
            int nameLength = InitializerFailures.WriteInitializerName(image, heaps, layout, typeRow, literals, nameStart);
            if (nameLength < 0) return nameLength; // malformed metadata or literal capacity, never a silent trap
            if (nameLength == 0) return -1;
            int messageStart = nameStart + 2 * nameLength;
            int messageLength = InitializerFailures.WriteMessage(literals, messageStart, nameStart, nameLength);
            if (messageLength < 0) return messageLength;
            byte[] coreLib = bundle.Get(found[0]);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            int constructor = indices[bases[found[0]] + found[1]] - 1;
            if (constructor < 0)
            {
                functions = Register(bundle, coreLib, coreLayout, coreHeaps, found[0], found[1], 0, owners, rows, contexts,
                    bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
                constructor = functions - 1;
            }
            int shape = offsets[constructor];
            if (arities[constructor] != 4) return -1;
            int exceptionType = signatures[shape + 4];
            // Owner 0 with a reserved negative row, as the shadow-stack and pin globals use: an
            // owner of -2 or below would be read as a runtime type descriptor.
            int cacheRow = InitializerFailures.CacheRow(owner, source);
            if (cacheRow == 0) return -2;
            // Each closed declaring layout owns its cached failure object.
            int cache = StaticFields.Register(globals, 0, cacheRow, ObjectReference, context);
            if (cache < 0) return cache;
            literalSize[0] = messageStart + 2 * messageLength;
            failure[TypeInitializerWasm.FailureConstructor] = constructor;
            failure[TypeInitializerWasm.FailureClass] = signatures[shape + 1];
            failure[TypeInitializerWasm.FailureNameStart] = nameStart;
            failure[TypeInitializerWasm.FailureNameLength] = nameLength;
            failure[TypeInitializerWasm.FailureMessageStart] = messageStart;
            failure[TypeInitializerWasm.FailureMessageLength] = messageLength;
            failure[TypeInitializerWasm.FailureExceptionClass] = exceptionType;
            failure[TypeInitializerWasm.FailureCache] = cache + 1;
            // Step 2: the CoreLib exception for each fixed tag, built with its parameterless
            // constructor (default message from SR, decision 0081). Unbound ones keep the trap.
            var fixedTable = new int[2 * TypeInitializerWasm.FixedFailureCount];
            functions = BindDefaultExceptions(bundle, found[0], owners, rows, contexts, bases, indices, arities, offsets,
                signatures, objects, functions, fixedTable);
            if (functions < 0) return functions;
            for (int i = 0; i < fixedTable.Length; i++) failure[TypeInitializerWasm.FailureFixed + i] = fixedTable[i];
            return functions;
        }

        // For fixed failure i, table[2 * i] is CoreLib's parameterless constructor (function index, or
        // -1) and table[2 * i + 1] its class. Only where the CLR's runtime-raised exception carries that
        // same default message: a failed cast names its types and the argument checks name their
        // parameter, so those stay -1 rather than build an object with a different Message.
        private static int BindDefaultExceptions(BundleImages bundle, int core, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions, int[] table)
        {
            for (int i = 0; i < table.Length; i += 2) table[i] = -1;
            byte[] coreLib = bundle.Get(core);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            for (int i = 0; 2 * i < table.Length; i++)
            {
                if (!TypeInitializerWasm.DefaultMessageMatches(i)) continue;
                int type = ObjectLayouts.FindTypeDefinition(coreLib, coreHeaps, coreLayout, "System", FixedFailureTypeName(i));
                int row = type == 0 ? 0 : InitializerFailures.FindDefaultConstructor(coreLib, coreHeaps, coreLayout, type);
                if (row == 0) continue;
                int linked = indices[bases[core] + row] - 1;
                if (linked < 0)
                {
                    functions = Register(bundle, coreLib, coreLayout, coreHeaps, core, row, 0, owners, rows, contexts,
                        bases, indices, arities, offsets, signatures, objects, functions);
                    if (functions < 0) return functions;
                    linked = functions - 1;
                }
                table[2 * i] = linked;
                table[2 * i + 1] = signatures[offsets[linked] + 1];
            }
            return functions;
        }

        // Stage 155 (decision 0082): a bound catch handler needs an object for everything its clause
        // receives. A thrown managed object is one already; a fixed tag the CLR raises with the default
        // message is built from CoreLib's parameterless constructor (bound here into fixedObjects). A
        // clause that cannot receive objects (no linked class), or that receives such a fixed tag while
        // CoreLib's constructor cannot be bound, is diagnosed at its handler.
        private static int BindCaughtExceptions(BundleImages bundle, int[] clauses, int[] location, int[] owners, int[] rows,
            int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects,
            int functions, int[] fixedObjects)
        {
            int needed = 0;
            for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
            {
                if (!ExceptionClauses.IsBound(clauses, clause)) continue;
                int mask = clauses[clause + ExceptionClauses.Mask];
                if (location.Length != 0) location[2] = ExceptionClauses.HandlerOffset(clauses, clause);
                if (!ManagedExceptionClauses.CatchesObjects(mask)) return -2;
                needed = needed | (ManagedExceptionClauses.FixedBits(mask) & ((1 << ExceptionDispatchWasm.FixedObjectCount) - 1));
            }
            if (needed != 0)
            {
                var found = new int[2];
                if (InitializerFailures.FindCoreLib(bundle, found) < 0) return -1;
                if (found[0] >= 0)
                {
                    functions = BindDefaultExceptions(bundle, found[0], owners, rows, contexts, bases, indices, arities, offsets,
                        signatures, objects, functions, fixedObjects);
                    if (functions < 0) return functions;
                }
                for (int clause = 0; clause < clauses.Length; clause += ExceptionClauses.Width)
                {
                    if (!ExceptionClauses.IsBound(clauses, clause)) continue;
                    int bits = ManagedExceptionClauses.FixedBits(clauses[clause + ExceptionClauses.Mask]);
                    if (location.Length != 0) location[2] = ExceptionClauses.HandlerOffset(clauses, clause);
                    for (int tag = 0; tag < ExceptionDispatchWasm.FixedObjectCount; tag++)
                        if ((bits & (1 << tag)) != 0 && fixedObjects[2 * tag] < 0) return -2;
                }
            }
            if (location.Length != 0) location[2] = -1;
            return functions;
        }

        private static string FixedFailureTypeName(int i)
        {
            if (i == 0) return "OverflowException";
            if (i == 1) return "DivideByZeroException";
            if (i == 2) return "IndexOutOfRangeException";
            if (i == 3) return "NullReferenceException";
            if (i == 4) return "InvalidCastException";
            if (i == 5) return "ArgumentException";
            return "ArgumentNullException";
        }
    }
}
