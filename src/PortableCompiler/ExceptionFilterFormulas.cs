using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Lane C3b (Stage 691): an exception filter that is a pure Boolean function of the exception's runtime type,
    // reduced to a disjunction of conjunctions of type tests (`e is T` or `!(e is T)`). WinForms' Control.WmPaint has
    // `catch (Exception ex) when (!ex.IsCriticalException() || ex is …)`, where IsCriticalException is itself a chain
    // of `isinst` tests on its argument. ExceptionFilters handles plain disjunctions; this handles negation, nested
    // branches and calls to such predicates.
    //
    // The filter's IL is explored symbolically along every path. Its values are:
    // - the exception, or `isinst T` of it;
    // - null and integer constants;
    // - literals (the 0/1 result of a type test, possibly negated).
    // Branches on a test fork the path with the literal assumed true or false. A call to a static `bool M(Exception)`
    // whose body uses only the same operations is explored inline. Every path reaching `endfilter` with 1 (or a
    // literal) contributes its assumptions as a term.
    //
    // CLR semantics carried over: a filter runs in the first pass, before inner finally blocks, and may have side
    // effects. Here it is evaluated during dispatch, by testing the caught object (ref.test). That is
    // indistinguishable for a filter with no side effects whose result depends only on the exception's type; any
    // other instruction keeps the filter diagnosed (-2). Fixed-tag exceptions are exact CLR classes (ExceptionTypes),
    // so the formula is evaluated for each tag at compile time from each literal's catch mask.
    internal static class ExceptionFilterFormulas
    {
        internal const int MaximumLiterals = 16, MaximumTerms = 16;
        private const int MaximumPaths = 128, MaximumSteps = 4096, MaximumStack = 8, MaximumLocals = 64;
        // Symbolic values: [kind, argument].
        private const int Exception = 1, TypeTest = 2, Null = 3, Constant = 4, Literal = 5, Raw = 6;

        private sealed class Context
        {
            internal BundleImages Bundle;
            internal int[] Objects;
            internal int CallerType;
            internal readonly int[] LiteralMasks = new int[MaximumLiterals];
            internal int Literals;
            internal readonly int[] TermsTrue = new int[MaximumTerms];
            internal readonly int[] TermsFalse = new int[MaximumTerms];
            internal int Terms;
            internal int Steps, Paths;
            internal int Guard = -1; // the literal of the prologue's `isinst Exception`
            internal int ExceptionLocal = -1, DecisionLocal = -1;
            internal bool Failed;
        }

        // A path through one method body: the assumptions so far, the stack and the locals.
        private sealed class State
        {
            internal int Pc, Depth, True, False;
            internal readonly int[] Stack = new int[2 * MaximumStack];
            internal readonly int[] Locals = new int[2 * MaximumLocals];

            internal State Copy()
            {
                var copy = new State { Pc = Pc, Depth = Depth, True = True, False = False };
                for (int i = 0; i < Stack.Length; i++) copy.Stack[i] = Stack[i];
                for (int i = 0; i < Locals.Length; i++) copy.Locals[i] = Locals[i];
                return copy;
            }
        }

        // Writes the formula at filter[at..] ([literal count, literal masks..., term count, (true, false) bit pairs...])
        // and returns the clause mask (the fixed tags the filter accepts, plus the object tag and the guard's class), or
        // -2 when the filter is not such a function.
        internal static int Bind(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int callerType,
            int start, int end, int[] objects, int[] filter, int slot, int at)
        {
            var context = new Context { Bundle = bundle, Objects = objects, CallerType = callerType };
            var state = new State { Pc = start };
            state.Stack[0] = Raw;
            state.Depth = 1;
            Explore(context, image, layout, heaps, owner, state, start, end, true, null);
            if (context.Failed || context.Guard < 0 || context.Terms == 0) return -2;
            int guardMask = context.LiteralMasks[context.Guard];
            if (!ManagedExceptionClauses.CatchesObjects(guardMask)) return -2;
            int root = ManagedExceptionClauses.CaughtClass(guardMask);

            // Fixed tags: each is one exact CLR exception class, so every literal is decided by its catch mask.
            int combined = 0;
            for (int tag = 1; tag <= ExceptionTypes.Supported; tag <<= 1)
            {
                if ((ExceptionTypes.Supported & tag) == 0) continue;
                int truth = 0;
                for (int literal = 0; literal < context.Literals; literal++)
                    if ((ManagedExceptionClauses.FixedBits(context.LiteralMasks[literal]) & tag) != 0) truth |= 1 << literal;
                for (int term = 0; term < context.Terms; term++)
                    if ((context.TermsTrue[term] & ~truth) == 0 && (context.TermsFalse[term] & truth) == 0)
                    {
                        combined |= tag;
                        break;
                    }
            }
            // Thrown objects are tested at dispatch; every literal's class must be an exception class under the guard.
            for (int literal = 0; literal < context.Literals; literal++)
            {
                int mask = context.LiteralMasks[literal];
                if (!ManagedExceptionClauses.CatchesObjects(mask)) continue;
                int type = ManagedExceptionClauses.CaughtClass(mask);
                if (type != root && !ObjectLayouts.Inherits(objects, type, root)) return -2;
            }
            combined |= ExceptionTypes.Object | root << ExceptionTypes.ClassShift;

            // -1 when Roslyn passed the guarded exception on without a local (still nonzero: a recognized filter).
            filter[slot] = context.ExceptionLocal >= 0 ? context.ExceptionLocal + 1 : -1;
            filter[slot + 1] = context.DecisionLocal + 1;
            filter[at] = context.Literals;
            for (int i = 0; i < context.Literals; i++) filter[at + 1 + i] = context.LiteralMasks[i];
            int terms = at + 1 + MaximumLiterals;
            filter[terms] = context.Terms;
            for (int i = 0; i < context.Terms; i++)
            {
                filter[terms + 1 + 2 * i] = context.TermsTrue[i];
                filter[terms + 2 + 2 * i] = context.TermsFalse[i];
            }
            return combined;
        }

        internal const int Space = 1 + MaximumLiterals + 1 + 2 * MaximumTerms;

        // outcomes == null: the filter body (paths end at endfilter). Otherwise a predicate's body: each `ret` adds
        // [true bits, false bits, value kind, value argument] to outcomes.
        private static void Explore(Context context, byte[] image, int[] layout, int[] heaps, int owner, State state,
            int start, int end, bool filterBody, int[] outcomes)
        {
            while (!context.Failed)
            {
                if (++context.Steps > MaximumSteps) { context.Failed = true; return; }
                int pc = state.Pc;
                if (pc < start || pc >= end) { context.Failed = true; return; }
                int op = image[pc];
                if (op >= 0x16 && op <= 0x1e) { Push(context, state, Constant, op - 0x16); state.Pc = pc + 1; continue; }
                if (op == 0x1f && pc + 1 < end) { Push(context, state, Constant, unchecked((sbyte)image[pc + 1])); state.Pc = pc + 2; continue; }
                if (op == 0x14) { Push(context, state, Null, 0); state.Pc = pc + 1; continue; }
                if (op == 0x25)
                {
                    if (state.Depth == 0) { context.Failed = true; return; }
                    Push(context, state, state.Stack[2 * state.Depth - 2], state.Stack[2 * state.Depth - 1]);
                    state.Pc = pc + 1;
                    continue;
                }
                if (op == 0x26) { Pop(context, state); state.Pc = pc + 1; continue; }
                if (op == 0x02 && !filterBody)
                {
                    Push(context, state, Exception, 0);
                    state.Pc = pc + 1;
                    continue;
                }
                int local = op >= 0x06 && op <= 0x09 ? op - 0x06 : op == 0x11 && pc + 1 < end ? image[pc + 1] : -1;
                if (local >= 0)
                {
                    if (local >= MaximumLocals || state.Locals[2 * local] == 0) { context.Failed = true; return; }
                    Push(context, state, state.Locals[2 * local], state.Locals[2 * local + 1]);
                    state.Pc = pc + (op == 0x11 ? 2 : 1);
                    continue;
                }
                local = op >= 0x0a && op <= 0x0d ? op - 0x0a : op == 0x13 && pc + 1 < end ? image[pc + 1] : -1;
                if (local >= 0)
                {
                    if (local >= MaximumLocals || state.Depth == 0) { context.Failed = true; return; }
                    int kind = state.Stack[2 * state.Depth - 2], argument = state.Stack[2 * state.Depth - 1];
                    state.Depth--;
                    // The prologue stores the guarded exception: a type test whose truth this path assumes.
                    if (kind == TypeTest && (state.True & 1 << argument) != 0) { kind = Exception; argument = 0; }
                    if (filterBody)
                    {
                        // At most one exception local and one decision local, private to the filter (ValidateLocals).
                        if (kind == Exception)
                        {
                            if (context.ExceptionLocal >= 0 && context.ExceptionLocal != local) { context.Failed = true; return; }
                            context.ExceptionLocal = local;
                        }
                        else
                        {
                            if (context.DecisionLocal >= 0 && context.DecisionLocal != local || local == context.ExceptionLocal)
                            { context.Failed = true; return; }
                            context.DecisionLocal = local;
                        }
                    }
                    state.Locals[2 * local] = kind;
                    state.Locals[2 * local + 1] = argument;
                    state.Pc = pc + (op == 0x13 ? 2 : 1);
                    continue;
                }
                if (op == 0x75 && end - pc >= 5)
                {
                    int token = unchecked((int)U32(image, (uint)pc + 1));
                    if (state.Depth == 0) { context.Failed = true; return; }
                    int kind = state.Stack[2 * state.Depth - 2];
                    if (IsGuarded(context, state, kind, state.Stack[2 * state.Depth - 1])) kind = Exception;
                    if (kind != Exception && kind != Raw) { context.Failed = true; return; }
                    // The prologue's guard (Raw) must be the platform Exception, as ExceptionFilters requires.
                    if (kind == Raw && !ExceptionFilters.IsExceptionGuard(image, layout, heaps, token)) { context.Failed = true; return; }
                    int literal = LiteralOf(context, image, layout, heaps, owner, token);
                    if (literal < 0) { context.Failed = true; return; }
                    if (kind == Raw) context.Guard = literal;
                    state.Stack[2 * state.Depth - 2] = TypeTest;
                    state.Stack[2 * state.Depth - 1] = literal;
                    state.Pc = pc + 5;
                    continue;
                }
                if (op == 0xfe && pc + 1 < end && (image[pc + 1] == 0x01 || image[pc + 1] == 0x03))
                {
                    if (!Compare(context, state, image[pc + 1] == 0x03)) { context.Failed = true; return; }
                    state.Pc = pc + 2;
                    continue;
                }
                if (op == 0xfe && pc + 1 < end && image[pc + 1] == 0x11 && filterBody)
                {
                    if (state.Depth != 1) { context.Failed = true; return; }
                    int kind = state.Stack[0], argument = state.Stack[1];
                    if (kind == Constant) { if (argument != 0) AddTerm(context, state.True, state.False); }
                    else if (kind == Literal) AddLiteralTerm(context, state, argument);
                    else context.Failed = true;
                    return;
                }
                if (op == 0x2a && !filterBody)
                {
                    if (state.Depth != 1 || outcomes[0] >= MaximumPaths) { context.Failed = true; return; }
                    int kind = state.Stack[0];
                    if (kind != Constant && kind != Literal) { context.Failed = true; return; }
                    int n = outcomes[0]++;
                    outcomes[1 + 4 * n] = state.True;
                    outcomes[2 + 4 * n] = state.False;
                    outcomes[3 + 4 * n] = kind;
                    outcomes[4 + 4 * n] = state.Stack[1];
                    return;
                }
                int target = BranchTarget(image, pc, end, out int next);
                if (target >= 0)
                {
                    if (op == 0x2b || op == 0x38)
                    {
                        if (target <= pc) { context.Failed = true; return; } // forward only: no loops
                        state.Pc = target;
                        continue;
                    }
                    bool whenTrue = op == 0x2d || op == 0x3a;
                    if (state.Depth == 0 || target <= pc) { context.Failed = true; return; }
                    int kind = state.Stack[2 * state.Depth - 2], argument = state.Stack[2 * state.Depth - 1];
                    state.Depth--;
                    if (kind == Constant || kind == Null)
                    {
                        bool taken = (kind == Constant && argument != 0) == whenTrue;
                        state.Pc = taken ? target : next;
                        continue;
                    }
                    if (kind != TypeTest && kind != Literal) { context.Failed = true; return; }
                    int literal = kind == TypeTest ? argument : argument & 0xffff;
                    bool positive = kind == TypeTest || (argument & 0x10000) == 0;
                    // The branch is taken when the value is nonzero: when the literal holds (for a positive one).
                    if (++context.Paths > MaximumPaths) { context.Failed = true; return; }
                    State other = state.Copy();
                    bool takenWhenHolds = whenTrue == positive;
                    if (Assume(state, literal, takenWhenHolds ? true : false)) { state.Pc = target; }
                    else state.Pc = -1;
                    if (Assume(other, literal, takenWhenHolds ? false : true)) { other.Pc = next; }
                    else other.Pc = -1;
                    if (other.Pc >= 0) Explore(context, image, layout, heaps, owner, other, start, end, filterBody, outcomes);
                    if (state.Pc < 0) return;
                    continue;
                }
                if (op == 0x28 && end - pc >= 5)
                {
                    int token = unchecked((int)U32(image, (uint)pc + 1));
                    if (!Call(context, image, layout, heaps, owner, state, token, pc + 5, start, end, filterBody, outcomes)) context.Failed = true;
                    return; // Call continues every outcome's path itself.
                }
                context.Failed = true;
                return;
            }
        }

        private static bool Call(Context context, byte[] image, int[] layout, int[] heaps, int owner, State state, int token,
            int resume, int start, int end, bool filterBody, int[] outcomes)
        {
            if (state.Depth == 0) return false;
            int argumentKind = state.Stack[2 * state.Depth - 2];
            if (argumentKind != Exception && !IsGuarded(context, state, argumentKind, state.Stack[2 * state.Depth - 1])) return false;
            // Resolve the predicate: a static, non-generic `bool M(Exception)` with an IL body.
            int target = owner, row;
            byte[] targetImage = image;
            int[] targetLayout = layout, targetHeaps = heaps;
            if ((uint)token >> 24 == 0x06) row = token & 0xffffff;
            else if ((uint)token >> 24 == 0x0a)
            {
                var symbol = new int[7];
                if (AssemblyBundle.Resolve(context.Bundle, image, layout, heaps, owner, token & 0xffffff, 0x28, false,
                    context.Objects, symbol, 0, context.CallerType) < 0) return false;
                target = symbol[0];
                row = symbol[1];
                if (target != owner)
                {
                    targetImage = context.Bundle.Get(target);
                    targetLayout = new int[4];
                    targetHeaps = new int[8];
                    if (CompressedTables.FindWithHeaps(targetImage, targetLayout, targetHeaps) < 0) return false;
                }
            }
            else return false;
            int flags = MethodDefinitions.ReadColumn(targetImage, targetLayout, row, 2);
            int implementation = MethodDefinitions.ReadColumn(targetImage, targetLayout, row, 1);
            if ((flags & 0x10) == 0 || (flags & 0x2400) != 0 || (implementation & 0x1037) != 0) return false;
            // Signature: default convention, one parameter, returns bool; the parameter a class (the exception).
            int blob = MethodDefinitions.ReadColumn(targetImage, targetLayout, row, 4);
            var cursor = new int[1];
            int limit = targetHeaps[0] + targetHeaps[1];
            int size = CompressedUnsigned(targetImage, targetHeaps[0] + blob, limit, cursor);
            int s = cursor[0];
            if (size < 4 || targetImage[s] != 0 || targetImage[s + 1] != 1 || targetImage[s + 2] != 2 || targetImage[s + 3] != 0x12)
                return false;
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(targetImage, targetLayout, row, 0));
            if (MethodBodies.Read(targetImage, rva, body) != 0 || body[1] == 0 || body[1] > 512 || body[5] != 0) return false;

            var outcomes2 = new int[1 + 4 * MaximumPaths];
            var callee = new State { Pc = body[0] };
            Explore(context, targetImage, targetLayout, targetHeaps, target, callee, body[0], body[0] + body[1], false, outcomes2);
            if (context.Failed) return false;
            for (int i = 0; i < outcomes2[0]; i++)
            {
                State path = i + 1 < outcomes2[0] ? state.Copy() : state;
                bool consistent = true;
                for (int literal = 0; literal < context.Literals && consistent; literal++)
                {
                    if ((outcomes2[1 + 4 * i] & 1 << literal) != 0) consistent = Assume(path, literal, true);
                    if (consistent && (outcomes2[2 + 4 * i] & 1 << literal) != 0) consistent = Assume(path, literal, false);
                }
                if (!consistent) continue;
                path.Depth--; // the exception argument
                Push(context, path, outcomes2[3 + 4 * i], outcomes2[4 + 4 * i]);
                path.Pc = resume;
                if (++context.Paths > MaximumPaths) return false;
                Explore(context, image, layout, heaps, owner, path, start, end, filterBody, outcomes);
                if (context.Failed) return false;
            }
            return true;
        }

        // The prologue's `isinst Exception` result on a path that assumed it non-null is the exception itself: Roslyn
        // passes it on without a local when the handler does not use one.
        private static bool IsGuarded(Context context, State state, int kind, int argument) =>
            kind == TypeTest && argument == context.Guard && (state.True & 1 << argument) != 0;

        // ceq or cgt.un on the top two values. Results are constants or literals (with bit 16 marking negation).
        private static bool Compare(Context context, State state, bool greaterUnsigned)
        {
            if (state.Depth < 2) return false;
            int leftKind = state.Stack[2 * state.Depth - 4], left = state.Stack[2 * state.Depth - 3];
            int rightKind = state.Stack[2 * state.Depth - 2], right = state.Stack[2 * state.Depth - 1];
            state.Depth -= 2;
            if (leftKind == Constant && rightKind == Constant)
            {
                Push(context, state, Constant, greaterUnsigned ? ((uint)left > (uint)right ? 1 : 0) : (left == right ? 1 : 0));
                return true;
            }
            // `isinst T; ldnull; cgt.un` is the test; with ceq it is the negated test.
            if (leftKind == TypeTest && rightKind == Null)
            {
                Push(context, state, Literal, left | (greaterUnsigned ? 0 : 0x10000));
                return true;
            }
            // A literal compared with 0: cgt.un keeps it, ceq negates it.
            if (leftKind == Literal && rightKind == Constant && right == 0)
            {
                Push(context, state, Literal, greaterUnsigned ? left : left ^ 0x10000);
                return true;
            }
            return false;
        }

        private static void AddLiteralTerm(Context context, State state, int literalValue)
        {
            State path = state.Copy();
            if (Assume(path, literalValue & 0xffff, (literalValue & 0x10000) == 0)) AddTerm(context, path.True, path.False);
        }

        private static void AddTerm(Context context, int whenTrue, int whenFalse)
        {
            if (context.Terms == MaximumTerms) { context.Failed = true; return; }
            context.TermsTrue[context.Terms] = whenTrue;
            context.TermsFalse[context.Terms] = whenFalse;
            context.Terms++;
        }

        private static bool Assume(State state, int literal, bool holds)
        {
            int bit = 1 << literal;
            if (holds) { if ((state.False & bit) != 0) return false; state.True |= bit; }
            else { if ((state.True & bit) != 0) return false; state.False |= bit; }
            return true;
        }

        private static int LiteralOf(Context context, byte[] image, int[] layout, int[] heaps, int owner, int token)
        {
            int mask = ManagedExceptionClauses.ClauseMask(context.Bundle, image, layout, heaps, owner, token, context.Objects);
            if (mask < 0) return -1;
            for (int i = 0; i < context.Literals; i++) if (context.LiteralMasks[i] == mask) return i;
            if (context.Literals == MaximumLiterals) return -1;
            context.LiteralMasks[context.Literals] = mask;
            return context.Literals++;
        }

        private static void Push(Context context, State state, int kind, int argument)
        {
            if (state.Depth == MaximumStack) { context.Failed = true; return; }
            state.Stack[2 * state.Depth] = kind;
            state.Stack[2 * state.Depth + 1] = argument;
            state.Depth++;
        }

        private static void Pop(Context context, State state)
        {
            if (state.Depth == 0) { context.Failed = true; return; }
            state.Depth--;
        }

        // The target of br/brtrue/brfalse (short or long) at pc, with `next` the following instruction; -1 otherwise.
        private static int BranchTarget(byte[] image, int pc, int end, out int next)
        {
            int op = image[pc];
            next = -1;
            if ((op == 0x2b || op == 0x2c || op == 0x2d) && pc + 1 < end)
            {
                next = pc + 2;
                return next + unchecked((sbyte)image[pc + 1]);
            }
            if ((op == 0x38 || op == 0x39 || op == 0x3a) && end - pc >= 5)
            {
                next = pc + 5;
                return next + unchecked((int)U32(image, (uint)pc + 1));
            }
            return -1;
        }

        // [] -> [i32]: the formula over the caught object in `objects` (an eqref local).
        internal static int Emit(byte[] code, int used, int[] filters, int at, int objects)
        {
            int literals = filters[at];
            int terms = at + 1 + MaximumLiterals;
            int count = filters[terms];
            for (int term = 0; term < count; term++)
            {
                int whenTrue = filters[terms + 1 + 2 * term], whenFalse = filters[terms + 2 + 2 * term];
                bool first = true;
                for (int literal = 0; literal < literals; literal++)
                {
                    bool positive = (whenTrue & 1 << literal) != 0;
                    if (!positive && (whenFalse & 1 << literal) == 0) continue;
                    used = Test(code, used, filters[at + 1 + literal], objects);
                    if (!positive) code[used++] = 0x45; // i32.eqz
                    if (!first) code[used++] = 0x71; // i32.and
                    first = false;
                }
                if (first) used = BranchWasm.Const(code, used, 1);
                if (term != 0) code[used++] = 0x72; // i32.or
            }
            if (count == 0) used = BranchWasm.Const(code, used, 0);
            return used;
        }

        // [] -> [i32]: whether the caught object is an instance of the literal's class (0 when no object can be).
        private static int Test(byte[] code, int used, int mask, int objects)
        {
            if (!ManagedExceptionClauses.CatchesObjects(mask)) return BranchWasm.Const(code, used, 0);
            int type = ManagedExceptionClauses.CaughtClass(mask);
            if (type == ObjectLayouts.ObjectReference)
            {
                // Every thrown object is an object: ref.is_null is false for the caught (non-null) reference.
                return BranchWasm.Const(code, used, 1);
            }
            used = BranchWasm.Local(code, used, 0x20, objects);
            code[used++] = 0xfb;
            code[used++] = 20; // ref.test (ref T)
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
        }

        internal static int Bytes(int[] filters, int at)
        {
            int count = filters[at + 1 + MaximumLiterals];
            return 8 + count * (8 + filters[at] * 12);
        }
    }
}
