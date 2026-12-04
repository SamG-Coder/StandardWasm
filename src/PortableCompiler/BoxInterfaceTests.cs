using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #232 (startup trace): `box !!0; isinst I` for a closed value type T, as CoreLib's
    // DefaultInterpolatedStringHandler.AppendFormatted<T> tests `value is IFormattable`. The CLR's JIT decides it
    // when it compiles the instantiation: a box of a value type is never null, so the result is the box when T
    // implements I (variance included) and null otherwise. Here the boxed value is typed Object, which decision 0110
    // lets hold a runtime type descriptor, so the runtime interface test was a located -2. The test folds at link time
    // instead:
    // - followed by brtrue/brfalse (the common shape): the value is popped and the branch becomes always or never taken;
    // - otherwise, implemented: the isinst retypes the box to I (WidenReference) and the box lowers as usual; not
    //   implemented: the value is popped and null is pushed.
    // Enums (whose interfaces come from System.Enum), Nullable<T> (a null box) and byref-like values keep the existing
    // path, as does any T whose interface membership cannot be read.
    internal static class BoxInterfaceTests
    {
        // Returns 1 when the box record itself was rewritten (the caller skips its lowering), 0 to lower the box as
        // usual, or a negative status.
        internal static int TryFold(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int slot, int[] clauses)
        {
            int test = records[slot + 2] * Width;
            if (test >= records.Length || records[test] != TestClass || ValueOperands.Entry(records, test / Width, clauses))
                return 0;
            int type = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps, owner,
                records[slot + 1] & 0xffffff, context, objects, methodArguments);
            if (type < 0) return type == -2 ? 0 : type;
            bool scalar = GenericScalar.IsScalar(type);
            if (!scalar && (ObjectLayouts.IsEnumKey(type) || !ObjectLayouts.IsValueType(objects, type) ||
                ObjectLayouts.IsNullableValueType(objects, type) || ObjectLayouts.IsByRefLikeValue(objects, type))) return 0;
            int coded = records[test + 1];
            if ((coded & 3) == 2) return 0; // A generic interface target keeps the runtime test.
            int target = BundleLayouts.RegisterReference(bundle, image, layout, heaps, owner, coded, objects);
            if (target < 0) return target == -2 ? 0 : target;
            if (target < ObjectLayouts.FirstClass || !ObjectLayouts.IsInterface(objects, target)) return 0;
            int arity = ObjectLayouts.ArgumentCount(objects, target);
            var required = new int[2 + arity];
            required[0] = ObjectLayouts.AssemblyOf(objects, target);
            required[1] = ObjectLayouts.TypeDef(objects, target);
            for (int argument = 0; argument < arity; argument++) required[argument + 2] = ObjectLayouts.Argument(objects, target, argument);
            int implements = BundleConstraints.Implements(bundle, objects, type, required, 0, variant: true);
            if (implements < 0) return implements == -2 ? 0 : implements;

            int branch = records[test + 2] * Width;
            if (branch < records.Length && records[branch] == Conditional && !ValueOperands.Entry(records, branch / Width, clauses) &&
                (records[branch + 3] == 0 || records[branch + 3] == 0x45))
            {
                // brtrue (0) is taken exactly when the box implements I; brfalse (0x45) exactly when it does not.
                bool taken = (records[branch + 3] == 0) == (implements != 0);
                records[slot] = Pop;
                records[test] = Nop;
                records[branch] = taken ? Branch : Nop;
                records[branch + 3] = 0;
                return 1;
            }
            if (implements != 0)
            {
                // The box itself is the result, retyped from Object to I (both eqref) without a run-time test.
                records[test] = WidenReference;
                records[test + 1] = ObjectLayouts.ObjectReference;
                records[test + 3] = target;
                return 0;
            }
            records[slot] = Pop;
            records[test] = NullLiteral;
            records[test + 1] = 0;
            records[test + 3] = 0;
            return 1;
        }
    }
}
