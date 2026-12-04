using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    internal static class AggregateBoxAssignments
    {
        internal static int Bind(BundleImages bundle, int[] objects, int[] records,
            int[] frame, int result, int[] clauses, int[] diagnostic, int[] arities = null, int[] offsets = null, int[] signatures = null,
            int[] virtualTypes = null)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != BoxAggregate) continue;
                int next = records[slot + 2];
                if (next >= records.Length / Width) continue;
                int target = Target(records, next * Width, frame, result, arities, offsets, signatures, virtualTypes);
                if (!ObjectLayouts.IsInterface(objects, target) || ValueOperands.Entry(records, next, clauses)) continue;

                // The store or return receives this exact box on its only
                // incoming edge. An ordinary object may reach any shared
                // consumer, so retain normal validation when there is a join.
                int type = records[slot + 1];
                int count = ObjectLayouts.ArgumentCount(objects, target);
                var required = new int[2 + count];
                required[0] = ObjectLayouts.AssemblyOf(objects, target);
                required[1] = ObjectLayouts.TypeDef(objects, target);
                for (int i = 0; i < count; i++) required[2 + i] = ObjectLayouts.Argument(objects, target, i);
                int status = BundleConstraints.Implements(bundle, objects, type, required, 0);
                if (status == -1 || status == -3)
                {
                    if (diagnostic.Length != 0) diagnostic[2] = slot / Width;
                    return status;
                }
                if (status <= 0) continue;

                // Both an interface and the box use eqref. Keep the same
                // allocation and copied snapshot while typing the result.
                records[slot] = BoxAggregateToInterface;
                records[slot + 1] = FieldAccess.Encode(type, target);
            }
            return 0;
        }

        private static int Target(int[] records, int slot, int[] frame, int result, int[] arities, int[] offsets, int[] signatures,
            int[] virtualTypes)
        {
            int kind = records[slot];
            // #232: the box is the receiver of a virtual call with no other arguments, as `constrained. T callvirt
            // IHandle<HWND>::get_Wrapper` becomes for a value T that inherits the default body
            // (ConstrainedValueCalls.LowerDefaultBody), or C#'s `((I)value).M()`. Its type is the call's receiver
            // (virtualTypes: the result at the operand, then the receiver).
            if (kind == VirtualCall && virtualTypes != null && records[slot + 3] == 1)
            {
                int shape = records[slot + 1];
                return shape >= 0 && shape + 1 < virtualTypes.Length ? virtualTypes[shape + 1] : 0;
            }
            // Swarm G4 (#232): the box is the last argument of a linked call or newobj, as WinForms'
            // ToolStripPanelRowControlCollection.GetEnumerator passes its boxed List<T>.Enumerator to a constructor taking
            // IEnumerator (Stage 755). Its type is that parameter's (CallShape: parameters start at offset + 1).
            if ((kind == Call || kind == NewObject) && arities != null)
            {
                int function = records[slot + 1];
                if (function < 0 || function >= arities.Length || arities[function] < (kind == NewObject ? 2 : 1)) return 0;
                return signatures[offsets[function] + arities[function]];
            }
            if (kind == SetField || kind == SetReferenceField || kind == UpdateConstructorField)
                return FieldAccess.Storage(records[slot + 3]);
            if (kind == Store) return frame[records[slot + 1]];
            if (kind == StoreStaticField) return records[slot + 3]; // swarm G4: a static interface field
            return kind == Return ? result : 0;
        }
    }
}
