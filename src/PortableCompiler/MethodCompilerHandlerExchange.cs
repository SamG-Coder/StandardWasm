using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // MethodCompiler, fused handler exchange: Interlocked.CompareExchange on an event-handler or general
    // delegate field (Stages 181 and 221, decision 0092), linked as one ExchangeHandlerField operation.
    internal static partial class MethodCompiler
    {
        private static bool LinkExchange(BundleImages bundle, byte[] image, int[] heaps, int[] layout, int owner, int[] objects,
            int[] records, int slot)
        {
            // Keep the interior reference confined to this fused operation.
            // Only local/argument loads can occur between ldflda and the call.
            int storage = FieldAccess.Storage(records[slot + 3]);
            if (storage != EventHandlerReference && !DelegateShapes.IsKey(storage)) return false;
            int replacement = records[slot + 2] * BranchIl.Width;
            if (replacement >= records.Length || records[replacement] != BranchIl.Load || records[replacement + 3] != 0)
                return false;
            int comparand = records[replacement + 2] * BranchIl.Width;
            if (comparand >= records.Length || records[comparand] != BranchIl.Load || records[comparand + 3] != 0)
                return false;
            int call = records[comparand + 2] * BranchIl.Width;
            // Stage 181: CoreLib's own accessors name CompareExchange<EventHandler> by MethodDef.
            if (call >= records.Length || records[call] != BranchIl.MethodSpecCall || records[call + 3] != 0) return false;
            if (storage == EventHandlerReference)
            {
                if (!EventMetadata.IsHandlerExchange(image, heaps, layout, records[call + 1]) &&
                    !CoreLibDelegateDefinitions.IsHandlerExchange(image, heaps, layout, records[call + 1]))
                    return false;
            }
            else
            {
                // Stage 221 (decision 0092): CompareExchange<K> on a field of general delegate key K.
                // Identity comparison of invocation lists is the CLR's reference comparison.
                int argument = EventMetadata.ExchangeArgument(image, heaps, layout, records[call + 1]);
                if (argument > 0)
                {
                    if (BundleLayouts.RegisterReference(bundle, image, layout, heaps, owner, argument, objects) != storage)
                        return false;
                }
                else
                {
                    // Swarm G4 (#329): CompareExchange<EventHandler<T>> names a GENERICINST. Its key must be
                    // the field's own key; an open argument (!0 of a generic declaring class) reads as a
                    // different storage and keeps the ordinary call's diagnostic.
                    var range = new int[2];
                    if (!EventMetadata.ExchangeInstantiation(image, heaps, layout, records[call + 1], range)) return false;
                    var next = new int[] { range[0] };
                    int key = ManagedReferenceSignatures.Read(bundle, image, layout, heaps, owner, next, range[1], 0, objects, 0);
                    if (key != storage || next[0] != range[1]) return false;
                }
            }

            // The field token's operand bytes have no IR instructions. Keep
            // the two captured frame indices in their unused operand slots.
            records[slot + BranchIl.Width + 1] = records[replacement + 1];
            records[slot + 2 * BranchIl.Width + 1] = records[comparand + 1];
            records[slot] = BranchIl.ExchangeHandlerField;
            records[slot + 2] = records[call + 2];
            records[replacement] = 0;
            records[comparand] = 0;
            records[call] = 0;
            return true;
        }
    }
}
