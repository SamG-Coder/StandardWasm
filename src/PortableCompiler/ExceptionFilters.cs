using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    internal static class ExceptionFilters
    {
        // Recognize a pure type-test disjunction, `catch (Exception e) when (e is A || e is B || ...)` (or C# 9's
        // `e is A or B or ...`), with 2 to MaximumTypes alternatives. Roslyn emits it as:
        //   isinst Exception; dup; brtrue.s ACCEPT; pop; ldc.i4.0; br.s END
        //   ACCEPT: stloc e
        //   ldloc e; isinst A; brtrue.s YES      (once per alternative but the last)
        //   ldloc e; isinst Z; brfalse.s NO      (the last alternative)
        //   YES: ldc.i4.1; stloc d; br.s LOAD
        //   NO:  ldc.i4.0; stloc d
        //   LOAD: ldloc d; ldc.i4.0; cgt.un
        //   END: endfilter
        // The `e is A || e is B || ...` form ends differently, with no decision local:
        //   ldloc e; isinst Z; ldnull; cgt.un; br.s LOAD
        //   YES: ldc.i4.1
        //   LOAD: ldc.i4.0; cgt.un
        //   END: endfilter
        // Every branch target is checked, and the locals must stay private to the removed block.
        // CLR semantics carried over exactly: the CLR runs the tests in IL order and stops at the first
        // match, and swallows an exception the filter raises, treating it as false. None of that is
        // observable here: isinst and ldloc can't throw and have no side effects, so testing every
        // alternative at dispatch (ref.test, OR'd) selects the same handler. Filters run in the CLR's
        // first pass, before inner finally blocks; a pure type test can't observe that order either.
        // Any other filter body stays -2.
        //
        // filter[slot..slot + Width): exception local + 1, decision local + 1 (0 for the `||` form), then each alternative's
        // clause mask in IL order (0 past the last). The returned clause mask holds every alternative's
        // fixed-tag bits and, when an alternative catches objects, the object tag with the guard's class
        // (System.Exception): a bound handler receives that type, never the first alternative's.
        // The disjunction above, or else (Stage 691) any filter ExceptionFilterFormulas reduces to a formula over the
        // exception's type tests (filter[slot + 2] = FormulaMode).
        internal static int Bind(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int start, int end, int[] objects, int[] filter, int slot, int callerType = 0)
        {
            int disjunction = BindDisjunction(bundle, image, layout, heaps, owner, start, end, objects, filter, slot);
            if (disjunction != -2) return disjunction;
            for (int i = slot; i < slot + Width; i++) filter[i] = 0;
            int formula = ExceptionFilterFormulas.Bind(bundle, image, layout, heaps, owner, callerType, start, end, objects,
                filter, slot, slot + Alternatives);
            if (formula < 0)
            {
                for (int i = slot; i < slot + Width; i++) filter[i] = 0;
                return -2;
            }
            filter[slot + 2] = FormulaMode;
            return formula;
        }

        internal const int FormulaMode = 1;

        internal static bool IsFormula(int[] filters, int slot) =>
            filters != null && filters.Length > slot + 2 && filters[slot] != 0 && filters[slot + 2] == FormulaMode;

        internal static int FormulaAt(int slot) => slot + Alternatives;

        // The dispatch code the formula filters add (MethodCompiler's handler budget).
        internal static int FormulaBytes(int[] filters)
        {
            int bytes = 0;
            for (int slot = 0; slot + Width <= filters.Length; slot += Width)
                if (IsFormula(filters, slot)) bytes += ExceptionFilterFormulas.Bytes(filters, slot + Alternatives);
            return bytes;
        }

        private static int BindDisjunction(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int start, int end, int[] objects, int[] filter, int slot)
        {
            var cursor = new int[] { start };
            int guard = TypeTest(image, cursor, end);
            if (guard < 0 || !Take(image, cursor, end, 0x25)) return -2;
            int acceptException = BranchTarget(image, cursor, end, 0x2d);
            if (!Take(image, cursor, end, 0x26) || !Take(image, cursor, end, 0x16)) return -2;
            int rejectException = BranchTarget(image, cursor, end, 0x2b);
            if (acceptException != cursor[0]) return -2;
            if (cursor[0] < end && image[cursor[0]] == 0x28)
                return BindPredicate(bundle, image, layout, heaps, owner, cursor, end, rejectException, guard, objects, filter, slot);
            int exception = LocalIndex(image, cursor, end, true);
            if (exception < 0) return -2;
            var tokens = new int[MaximumTypes];
            int count = 0, accept = -1, rejectLast = -1, loadValue = -1;
            while (rejectLast < 0 && loadValue < 0)
            {
                if (count == MaximumTypes || LocalIndex(image, cursor, end, false) != exception) return -2;
                int token = TypeTest(image, cursor, end);
                if (token < 0 || cursor[0] >= end) return -2;
                tokens[count++] = token;
                if (image[cursor[0]] == 0x2c) { rejectLast = BranchTarget(image, cursor, end, 0x2c); continue; }
                if (image[cursor[0]] == 0x14)
                {
                    // The || form: the last test's own value, ldnull; cgt.un, goes straight to LOAD.
                    if (!Take(image, cursor, end, 0x14) || !Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 3)) return -2;
                    loadValue = BranchTarget(image, cursor, end, 0x2b);
                    if (loadValue < 0) return -2;
                    continue;
                }
                int target = BranchTarget(image, cursor, end, 0x2d);
                if (target < 0 || accept >= 0 && target != accept) return -2;
                accept = target;
            }
            if (count < 2 || accept != cursor[0] || !Take(image, cursor, end, 0x17)) return -2;
            int decision = -1;
            if (loadValue >= 0)
            {
                if (loadValue != cursor[0]) return -2;
            }
            else
            {
                decision = LocalIndex(image, cursor, end, true);
                if (decision < 0 || decision == exception) return -2;
                int loadDecision = BranchTarget(image, cursor, end, 0x2b);
                if (rejectLast != cursor[0] || !Take(image, cursor, end, 0x16) ||
                    LocalIndex(image, cursor, end, true) != decision || loadDecision != cursor[0] ||
                    LocalIndex(image, cursor, end, false) != decision) return -2;
            }
            if (!Take(image, cursor, end, 0x16) || !Take(image, cursor, end, 0xfe) ||
                !Take(image, cursor, end, 3) || rejectException != cursor[0] ||
                !Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 0x11) || cursor[0] != end)
                return -2;

            if (!IsExceptionGuard(image, layout, heaps, guard)) return -2;
            int combined = 0, root = 0;
            bool objectsCaught = false;
            for (int i = 0; i < count; i++)
            {
                int mask = ManagedExceptionClauses.ClauseMask(bundle, image, layout, heaps, owner, tokens[i], objects);
                if (mask <= 0) return -2;
                filter[slot + Alternatives + i] = mask;
                combined |= ManagedExceptionClauses.FixedBits(mask);
                objectsCaught |= ManagedExceptionClauses.CatchesObjects(mask);
            }
            if (objectsCaught)
            {
                int baseMask = ManagedExceptionClauses.ClauseMask(bundle, image, layout, heaps, owner, guard, objects);
                if (!ManagedExceptionClauses.CatchesObjects(baseMask)) return -2;
                root = ManagedExceptionClauses.CaughtClass(baseMask);
                for (int i = 0; i < count; i++)
                    if (!IsExceptionSubtype(objects, filter[slot + Alternatives + i], root)) return -2;
                combined |= ExceptionTypes.Object | root << ExceptionTypes.ClassShift;
            }
            filter[slot] = exception + 1;
            filter[slot + 1] = decision + 1;
            return combined;
        }

        // Lane C2 (#329): the filter calls a static predicate of this assembly that is itself a type-test
        // disjunction, `catch (Exception ex) when (!IsCriticalFontException(ex))` in SystemFonts.DefaultFont:
        //   isinst Exception; dup; brtrue.s ACCEPT; pop; ldc.i4.0; br.s END
        //   ACCEPT: call M; [ldc.i4.0; ceq;] ldc.i4.0; cgt.un
        //   END: endfilter
        // M is `ldarg.0; isinst A; brtrue.s YES ... ldarg.0; isinst Z; brfalse.s NO; YES: ldc.i4.1; stloc d;
        // br.s LOAD; NO: ldc.i4.0; stloc d; LOAD: ldloc d; [ldc.i4.0; ceq;] ret`. The filter accepts exactly
        // the alternatives when the two optional negations cancel (IsCriticalFontException negates, and so
        // does its filter); any other pairing would select the complement and stays -2. Exact for the same
        // reason as the inline form: M runs only isinst, which can't throw and has no side effects. The
        // exception stays on the stack, so the clause has no filter locals (PredicateLocal).
        internal const int PredicateLocal = int.MaxValue;

        private static int BindPredicate(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner,
            int[] cursor, int end, int rejectException, int guard, int[] objects, int[] filter, int slot)
        {
            if (!Take(image, cursor, end, 0x28) || end - cursor[0] < 4) return -2;
            int token = unchecked((int)U32(image, (uint)cursor[0]));
            cursor[0] += 4;
            bool filterNegates = false;
            if (!Take(image, cursor, end, 0x16)) return -2;
            if (end - cursor[0] >= 2 && image[cursor[0]] == 0xfe && image[cursor[0] + 1] == 1) // ceq, not cgt.un
            {
                cursor[0] += 2;
                if (!Take(image, cursor, end, 0x16)) return -2; // ldc.i4.0
                filterNegates = true;
            }
            if (!Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 3) || rejectException != cursor[0] ||
                !Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 0x11) || cursor[0] != end) return -2;
            if ((uint)token >> 24 != 6 || !IsExceptionGuard(image, layout, heaps, guard)) return -2;

            int row = token & 0xffffff;
            int methods = CompressedTables.FindWithHeaps(image, new int[4], new int[8]);
            if (row < 1 || row > methods || (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0) return -2;
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, row, 0));
            if (rva == 0 || MethodBodies.Read(image, rva, body) != 0 || body[5] != 0) return -2;
            var tokens = new int[MaximumTypes];
            int count = PredicateTests(image, body[0], body[0] + body[1], tokens, filterNegates);
            if (count < 1) return -2;

            int combined = 0;
            bool objectsCaught = false;
            for (int i = 0; i < count; i++)
            {
                int mask = ManagedExceptionClauses.ClauseMask(bundle, image, layout, heaps, owner, tokens[i], objects);
                if (mask <= 0) return -2;
                filter[slot + Alternatives + i] = mask;
                combined |= ManagedExceptionClauses.FixedBits(mask);
                objectsCaught |= ManagedExceptionClauses.CatchesObjects(mask);
            }
            if (objectsCaught)
            {
                // Every object alternative must derive from the guard's class, the type a handler receives.
                int baseMask = ManagedExceptionClauses.ClauseMask(bundle, image, layout, heaps, owner, guard, objects);
                if (!ManagedExceptionClauses.CatchesObjects(baseMask)) return -2;
                int root = ManagedExceptionClauses.CaughtClass(baseMask);
                for (int i = 0; i < count; i++)
                    if (!IsExceptionSubtype(objects, filter[slot + Alternatives + i], root)) return -2;
                combined |= ExceptionTypes.Object | root << ExceptionTypes.ClassShift;
            }
            filter[slot] = PredicateLocal;
            filter[slot + 1] = 0;
            return combined;
        }

        // The type tokens of M's disjunction, or -2. `negated` is the filter's negation: M must negate too.
        // Two compiled forms: a decision local (SystemFonts.IsCriticalFontException), or the `||` form where
        // the last test's own value is returned and a matched earlier test returns its constant directly:
        //   ldarg.0; isinst A; brtrue.s YES ... ldarg.0; isinst Z; ldnull; cgt.un; [ldc.i4.0; ceq;] ret
        //   YES: ldc.i4.1 (or ldc.i4.0 when negated); ret
        private static int PredicateTests(byte[] image, int start, int end, int[] tokens, bool negated)
        {
            var cursor = new int[] { start };
            int count = 0, accept = -1, reject = -1;
            bool orForm = false;
            while (reject < 0 && !orForm)
            {
                if (count == MaximumTypes || !Take(image, cursor, end, 2)) return -2; // ldarg.0
                int token = TypeTest(image, cursor, end);
                if (token < 0 || cursor[0] >= end) return -2;
                tokens[count++] = token;
                if (image[cursor[0]] == 0x2c) { reject = BranchTarget(image, cursor, end, 0x2c); continue; }
                if (image[cursor[0]] == 0x14)
                {
                    if (!Take(image, cursor, end, 0x14) || !Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 3)) return -2;
                    orForm = true;
                    continue;
                }
                int target = BranchTarget(image, cursor, end, 0x2d);
                if (target < 0 || accept >= 0 && target != accept) return -2;
                accept = target;
            }
            bool predicateNegates = false;
            if (orForm)
            {
                if (Take(image, cursor, end, 0x16))
                {
                    if (!Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 1)) return -2; // ceq
                    predicateNegates = true;
                }
                if (!Take(image, cursor, end, 0x2a)) return -2;
                // A matched earlier test returns the constant: 1, or 0 when the predicate negates.
                if (count > 1 && (accept != cursor[0] || !Take(image, cursor, end, predicateNegates ? 0x16 : 0x17) ||
                    !Take(image, cursor, end, 0x2a))) return -2;
                return cursor[0] == end && predicateNegates == negated ? count : -2;
            }
            if (count > 1 && accept != cursor[0] || !Take(image, cursor, end, 0x17)) return -2;
            int decision = LocalIndex(image, cursor, end, true);
            if (decision < 0) return -2;
            int load = BranchTarget(image, cursor, end, 0x2b);
            if (reject != cursor[0] || !Take(image, cursor, end, 0x16) || LocalIndex(image, cursor, end, true) != decision ||
                load != cursor[0] || LocalIndex(image, cursor, end, false) != decision) return -2;
            if (Take(image, cursor, end, 0x16))
            {
                if (!Take(image, cursor, end, 0xfe) || !Take(image, cursor, end, 1)) return -2; // ceq
                predicateNegates = true;
            }
            if (!Take(image, cursor, end, 0x2a) || cursor[0] != end || predicateNegates != negated) return -2;
            return count;
        }

        // The object classes a filter clause tests, in IL order: [class, ...]; empty when it catches no objects.
        // A clause without a recognized filter (exception local 0) returns null.
        internal static int[] ObjectClasses(int[] filters, int slot)
        {
            if (filters == null || filters.Length == 0 || filters[slot] == 0 || IsFormula(filters, slot)) return null;
            int count = 0;
            for (int i = Alternatives; i < Width && filters[slot + i] != 0; i++)
                if (ManagedExceptionClauses.CatchesObjects(filters[slot + i])) count++;
            var classes = new int[count];
            count = 0;
            for (int i = Alternatives; i < Width && filters[slot + i] != 0; i++)
                if (ManagedExceptionClauses.CatchesObjects(filters[slot + i]))
                    classes[count++] = ManagedExceptionClauses.CaughtClass(filters[slot + i]);
            return classes;
        }

        private static bool Take(byte[] image, int[] cursor, int end, int expected)
        {
            int at = cursor[0];
            if (at >= end || image[at] != expected) return false;
            cursor[0] = at + 1;
            return true;
        }

        private static int TypeTest(byte[] image, int[] cursor, int end)
        {
            if (!Take(image, cursor, end, 0x75) || end - cursor[0] < 4) return -1;
            int token = unchecked((int)U32(image, (uint)cursor[0]));
            cursor[0] = cursor[0] + 4;
            return token;
        }

        private static int BranchTarget(byte[] image, int[] cursor, int end, int opcode)
        {
            if (!Take(image, cursor, end, opcode) || cursor[0] >= end) return -1;
            int at = cursor[0];
            cursor[0] = at + 1;
            return cursor[0] + unchecked((sbyte)image[at]);
        }

        private static int LocalIndex(byte[] image, int[] cursor, int end, bool store)
        {
            int at = cursor[0];
            if (at >= end) return -1;
            int opcode = image[at], first = store ? 0x0a : 6;
            if (opcode >= first && opcode < first + 4)
            {
                cursor[0] = at + 1;
                return opcode - first;
            }
            if (opcode == (store ? 0x13 : 0x11) && end - at >= 2)
            {
                cursor[0] = at + 2;
                return image[at + 1];
            }
            if (opcode == 0xfe && end - at >= 4 && image[at + 1] == (store ? 0x0e : 0x0c))
            {
                cursor[0] = at + 4;
                return (int)U16(image, (uint)at + 2);
            }
            return -1;
        }

        // Up to MaximumTypes alternatives per filter; a longer disjunction stays -2 (located at the filter).
        internal const int MaximumTypes = 8;
        // [exception local + 1, decision local + 1, mode, then the alternatives or the formula]
        private const int Alternatives = 3;
        internal const int Width = Alternatives + (MaximumTypes > ExceptionFilterFormulas.Space ? MaximumTypes : ExceptionFilterFormulas.Space);

        private static bool IsExceptionSubtype(int[] objects, int mask, int root)
        {
            if (!ManagedExceptionClauses.CatchesObjects(mask)) return true;
            int type = ManagedExceptionClauses.CaughtClass(mask);
            return type == root || ObjectLayouts.Inherits(objects, type, root);
        }

        internal static bool IsExceptionGuard(byte[] image, int[] layout, int[] heaps, int token)
        {
            if ((uint)token >> 24 != 1) return false;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadType(image, heaps, layout, token & 0xffffff, reference) < 0 ||
                reference[AssemblyReferences.Depth] != 0 ||
                !MatchesAscii(image, heaps, (uint)reference[2], "Exception") ||
                !MatchesAscii(image, heaps, (uint)reference[3], "System")) return false;
            var counts = new int[45];
            return MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) >= 0 &&
                PlatformAssemblyIdentity.IsPlatformAssembly(image, heaps, layout, counts, reference[AssemblyReferences.AssemblyRow]);
        }

        internal static int LocalKind(int[] filters, int local)
        {
            for (int slot = 0; slot < filters.Length; slot += Width)
            {
                if (filters[slot] == local + 1) return 1;
                if (filters[slot + 1] == local + 1) return 2;
            }
            return 0;
        }

        internal static int ValidateLocals(int[] records, int[] filters, int parameters, int locals, int[] location)
        {
            for (int clause = 0; clause < filters.Length; clause += Width)
            {
                if (filters[clause] == 0) continue;
                // A predicate filter (PredicateLocal) keeps the exception on the stack: no filter local.
                int exception = filters[clause] == PredicateLocal ? -1 : filters[clause] - 1;
                int decision = filters[clause + 1] - 1;
                if (exception >= locals || decision >= locals) return -1;
                for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
                {
                    int kind = records[slot];
                    if (kind != BranchIl.Load && kind != BranchIl.Store && kind != BranchIl.FrameAddress) continue;
                    int local = records[slot + 1] - parameters;
                    // decision is -1 in the || form, which has no decision local: an argument (local < 0) never matches it.
                    if (local < 0 || local != exception && local != decision) continue;
                    if (location.Length != 0) location[2] = slot / BranchIl.Width;
                    return -2;
                }
            }
            return 0;
        }
    }
}
