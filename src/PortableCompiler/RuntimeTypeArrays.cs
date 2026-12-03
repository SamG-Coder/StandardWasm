using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    internal static class RuntimeTypeArrays
    {
        internal static int Specialize(BundleImages bundle, int[] records, int[] frame,
            int parameters, int locals, int[] objects, int[] clauses)
        {
            for (int allocation = 0; allocation < records.Length; allocation += Width)
            {
                if (records[allocation] == VirtualCall &&
                    records[allocation + Width + 2] == RuntimeTypeGenericArguments)
                {
                    int receiver = ReflectionReceiver(records, allocation, clauses);
                    if (receiver >= 0 && IsDescriptorProducer(records, receiver, frame, parameters + locals))
                    {
                        int store = RecordWalk.Forward(records, allocation, clauses);
                        if (store >= 0)
                            SpecializeLocal(records, frame, parameters, locals, records[allocation + 2 * Width + 2],
                                records[allocation + 2 * Width + 1], store);
                    }
                    continue;
                }
                if (records[allocation] != NewArray) continue;
                int declared = records[allocation + 1];
                if (!RuntimeTypeLocals.IsLinkedSystemType(bundle, objects, ArrayElementKey(objects, declared))) continue;
                int after = ScanInitializer(records, allocation, frame, parameters + locals, clauses);
                if (after < 0) continue;
                int type = RegisterArray(objects, RuntimeTypeMetadata.Type);
                if (type < 0) return type;
                records[allocation + 1] = type;
                SpecializeLocal(records, frame, parameters, locals, declared, type, after);
            }
            return 0;
        }

        private static int ReflectionReceiver(int[] records, int call, int[] clauses)
        {
            int previous = RuntimeTypeRelations.Previous(records, call, clauses);
            if (previous < 0) return -1;
            if (records[previous] == Store)
            {
                // Roslyn can duplicate the Type once, call, store the array,
                // then reuse the lower Type for a second reflection call.
                int firstCall = RuntimeTypeRelations.Previous(records, previous, clauses);
                if (firstCall < 0 || records[firstCall] != VirtualCall ||
                    records[firstCall + Width + 2] != RuntimeTypeGenericArguments) return -1;
                previous = RuntimeTypeRelations.Previous(records, firstCall, clauses);
                if (previous < 0 || records[previous] != Dup) return -1;
            }
            return records[previous] == Dup ? RuntimeTypeRelations.Previous(records, previous, clauses) : previous;
        }

        private static bool IsDescriptorProducer(int[] records, int slot, int[] frame, int count)
        {
            int kind = records[slot], local = records[slot + 1];
            return kind == TypeFromHandle || kind == GetObjectType ||
                kind == Load && local >= 0 && local < count && frame[local] == RuntimeTypeMetadata.Type;
        }

        private static int ScanInitializer(int[] records, int allocation, int[] frame, int frameSize, int[] clauses)
        {
            int cursor = RecordWalk.Forward(records, allocation, clauses);
            bool descriptor = false;
            while (cursor >= 0 && records[cursor] == Dup)
            {
                int index = RecordWalk.Forward(records, cursor, clauses);
                if (index < 0 || records[index] != Constant) break;
                int value = RecordWalk.Forward(records, index, clauses);
                if (value < 0) break;
                int kind = records[value], local = records[value + 1];
                bool known = kind == Load && local >= 0 && local < frameSize && frame[local] == RuntimeTypeMetadata.Type;
                if (kind == LoadTypeToken)
                {
                    value = RecordWalk.Forward(records, value, clauses);
                    known = value >= 0 && records[value] == TypeFromHandle;
                }
                if (!known && kind != NullLiteral) break;
                int store = RecordWalk.Forward(records, value, clauses);
                if (store < 0 || records[store] != ArraySet || records[store + 1] != 0xa2 || records[store + 3] != 0) break;
                descriptor |= known;
                cursor = RecordWalk.Forward(records, store, clauses);
            }
            // The duplicated reference is the fresh array. Each proof follows a
            // single fall-through path until stelem.ref consumes that duplicate.
            return descriptor && cursor >= 0 ? cursor : -1;
        }

        private static void SpecializeLocal(int[] records, int[] frame, int parameters, int locals,
            int declared, int type, int store)
        {
            int local = records[store + 1];
            if (records[store] != Store || local < parameters || local - parameters >= locals || frame[local] != declared) return;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (slot != store && records[slot + 1] == local &&
                    (kind == Store || kind == FrameAddress || kind == LoadFrameLocation))
                    return;
            }
            // An unknown local write or address could change the representation.
            frame[local] = type;
        }
    }
}
