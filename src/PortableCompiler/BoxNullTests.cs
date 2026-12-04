using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    internal static class BoxNullTests
    {
        // The box's only consumer, as matched by NullTest.
        private const int NoTest = 0, BranchTest = 1, CompareTest = 2;

        // A non-nullable value cannot produce a null box. This pattern
        // observes only nullness, so it needs neither a box nor a reference layout.
        internal static bool TryFoldBoxNullTest(int[] records, int slot, int[] clauses)
        {
            int test = NullTest(records, slot, clauses);
            if (test == NoTest) return false;
            int literal = records[slot + 2] * Width;
            // Keep the original value evaluation, including its possible exceptions.
            records[slot] = Pop;
            if (test == BranchTest)
            {
                // brtrue always takes the edge. brfalse always falls through.
                records[literal] = records[literal + 3] == 0 ? Branch : Nop;
                records[literal + 3] = 0;
                return true;
            }
            int compare = records[literal + 2] * Width;
            records[literal] = Nop;
            records[compare + 1] = records[compare + 1] == 0x46 ? 0 : 1;
            records[compare] = Constant;
            records[compare + 3] = 0;
            return true;
        }

        // #232 (PropertyStore.TryGetValue<T>'s `return value is not null` for T = Color? or FormCornerPreference?):
        // ECMA-335 III.4.1 boxes a Nullable<T> as null when it has no value and as a boxed T otherwise, so a box that
        // only meets a null test observes exactly hasValue. The box becomes a read of that field from the value on the
        // stack: brtrue/brfalse branch on it directly, `ldnull; ceq` becomes `ldc.i4.0; ceq` (!hasValue) and
        // `ldnull; cgt.un` becomes `ldc.i4.0; cgt.un` (hasValue). Any other use of the box stays diagnosed.
        // hasValue is CoreLib's first declared Nullable<T> field (as NullableBoxing.HasFieldOrder relies on); a layout whose
        // first field is not a bool is left alone.
        internal static bool TryFoldNullableBoxNullTest(int[] objects, int type, int[] records, int slot, int[] clauses)
        {
            int hasValue = PrimitiveBoxing.Storage(0x02); // Boolean
            if (ObjectLayouts.FieldCount(objects, type) < 2 || ObjectLayouts.FieldTypeAt(objects, type, 0) != hasValue) return false;
            int test = NullTest(records, slot, clauses);
            if (test == NoTest) return false;
            records[slot] = GetField;
            records[slot + 1] = 0; // a value type has no base fields, so hasValue is ordinal 0
            records[slot + 3] = FieldAccess.Encode(type, hasValue);
            if (test == CompareTest)
            {
                int literal = records[slot + 2] * Width;
                records[literal] = Constant;
                records[literal + 1] = 0;
                records[literal + 3] = 0;
            }
            return true;
        }

        // Matches the box's single consumer: brtrue/brfalse, or `ldnull; ceq` / `ldnull; cgt.un`, none of them a
        // branch target.
        private static int NullTest(int[] records, int slot, int[] clauses)
        {
            int literal = records[slot + 2] * Width;
            if (literal >= records.Length || ValueOperands.Entry(records, literal / Width, clauses)) return NoTest;
            if (records[literal] == Conditional)
            {
                int condition = records[literal + 3];
                return condition == 0 || condition == 0x45 ? BranchTest : NoTest;
            }
            if (records[literal] != NullLiteral) return NoTest;
            int compare = records[literal + 2] * Width;
            if (compare >= records.Length || records[compare] != Binary ||
                ValueOperands.Entry(records, compare / Width, clauses)) return NoTest;
            int operation = records[compare + 1];
            return operation == 0x46 || operation == 0x4b ? CompareTest : NoTest;
        }
    }
}
