using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal sealed class RuntimeObjectTypes
    {
        internal readonly int[] Fixups = new int[1];
        private byte[] receivers;
        private bool anyClass, stringReceiver, interfaceReceiver;
        private int boxedElements, primitiveArrays, primitiveReceivers;
        private int[] enumTags;
        private int enumCount;

        internal bool HasEnumBoxes => enumCount != 0;

        internal void Include(int[] objects, int type)
        {
            if (type == ObjectReference) anyClass = true;
            if (type == String) stringReceiver = true;
            if (IsArray(type)) primitiveReceivers |= 1 << type;
            if (type < FirstClass) return;
            if (IsInterface(objects, type)) interfaceReceiver = true;
            if (receivers == null) receivers = new byte[MaxClasses];
            receivers[type - FirstClass] = 1;
        }

        internal int IncludeBox(int tag)
        {
            if (!BoxedEnums.IsTag(tag))
            {
                boxedElements |= 1 << tag;
                return 0;
            }
            if (enumTags == null) enumTags = new int[MaxClasses];
            for (int i = 0; i < enumCount; i++)
                if (enumTags[i] == tag) return 0;
            if (enumCount == enumTags.Length) return -3;
            enumTags[enumCount++] = tag;
            return 0;
        }
        internal void IncludePrimitiveArray(int element) => primitiveArrays |= 1 << element;

        // Decision 0196 (trapping mode): set when the build traps unsupported cases instead of failing.
        internal MissingAssemblyStubs Traps;

        // #232 (swarm G1): the class whose runtime type identity failed Write, so the build reports its assembly.
        internal int FailedType;

        internal int Write(BundleImages bundle, byte[] code, int position, int[] objects, int[] globals,
            PrimitiveArrayWasm arrayHeaps, AggregateBoxPlan aggregateBoxes)
        {
            int trapGlobal = -1;
            if (code.Length - position < 3) return -3;
            code[position++] = 0; // no locals besides the receiver
            // Parents precede children in the nominal GC group. Test the most
            // derived layouts first, even if linked after the GetType call.
            for (int index = objects[0] - 1; index >= 0; index--)
            {
                int type = FirstClass + index;
                if (IsValueType(objects, type) || IsInterface(objects, type) || PrimitiveBoxing.IsLayout(objects, type) ||
                    AggregateBoxing.IsLayout(objects, type) || !Includes(objects, type)) continue;
                int descriptor = RuntimeTypeTokens.BindLayout(bundle, objects, type, globals);
                // Decision 0196: in trapping mode a class whose runtime type identity cannot be bound gets its
                // own case, in the same most-derived-first position, that names its trap and traps. Skipping
                // it would let the object match its parent's ref.test and silently report the parent type.
                if (descriptor == -2 && Traps != null)
                {
                    int element = ArrayElementKey(objects, type);
                    bool classElement = element >= FirstClass && element - FirstClass < objects[0];
                    int ordinal = Traps.AddTypeTrap(bundle, AssemblyOf(objects, type), TypeDef(objects, type), type,
                        element != 0, classElement ? AssemblyOf(objects, element) : -1, classElement ? TypeDef(objects, element) : 0);
                    if (ordinal > 0)
                    {
                        if (trapGlobal < 0)
                        {
                            trapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, SignatureTypes.I32);
                            if (trapGlobal < 0) return trapGlobal;
                        }
                        position = TrapCase(code, position, WasmBinary.HeapType(type), ordinal, trapGlobal);
                        if (position < 0) return position;
                        continue;
                    }
                }
                if (descriptor < 0)
                {
                    FailedType = type;
                    return descriptor;
                }
                position = HeapCase(code, position, WasmBinary.HeapType(type), descriptor);
                if (position < 0) return position;
            }
            if (anyClass || stringReceiver)
            {
                var identity = new int[2];
                int status = RuntimeTypeTokens.FindCoreType(bundle, "String", identity);
                if (status < 0 && (status != -6 || stringReceiver)) return status;
                if (status == 0)
                {
                    int descriptor = RuntimeTypeTokens.BindIdentity(globals, identity[0], identity[1]);
                    if (descriptor < 0) return descriptor;
                    position = HeapCase(code, position, WasmBinary.HeapType(String), descriptor);
                    if (position < 0) return position;
                }
            }
            if (anyClass)
            {
                int descriptor = RuntimeTypeTokens.BindIdentity(globals, AssemblyBundle.ObjectOwner, 0);
                if (descriptor < 0) return descriptor;
                position = HeapCase(code, position, WasmBinary.RootObjectHeap, descriptor);
                if (position < 0) return position;
                if (boxedElements != 0)
                {
                    position = BoxCases(bundle, code, position, objects, globals);
                    if (position < 0) return position;
                }
            }
            if ((anyClass || interfaceReceiver) && enumCount != 0)
            {
                position = WriteEnumTypes(code, position, objects);
                if (position < 0) return position;
            }
            if ((anyClass || interfaceReceiver) && aggregateBoxes.Count != 0)
            {
                position = WriteAggregateTypes(code, position, objects, aggregateBoxes);
                if (position < 0) return position;
            }
            for (int element = PrimitiveArrayWasm.FirstElement; element < PrimitiveArrayWasm.EndElement; element++)
            {
                if ((primitiveArrays & (1 << element)) == 0 ||
                    (!anyClass && (primitiveReceivers & (1 << ArrayTypeRefs.Storage(element))) == 0)) continue;
                int descriptor = RuntimeTypeTokens.BindIdentity(globals, AssemblyBundle.ObjectOwner,
                    RuntimeTypeTokens.PrimitiveVectorKey + element);
                if (descriptor < 0) return descriptor;
                position = HeapCase(code, position, element, descriptor, arrayHeaps);
                if (position < 0) return position;
            }
            // Representations without exact runtime type identity must fail
            // rather than substituting the static Object type.
            if (code.Length - position < 2) return -3;
            code[position++] = 0x00;
            code[position++] = 0x0b;
            return position;
        }

        private int WriteEnumTypes(byte[] code, int position, int[] objects)
        {
            if (code.Length - position < 14) return -3;
            int layout = PrimitiveBoxing.FindLayout(objects);
            position = PrimitiveBoxing.TestType(code, position, 0, layout);
            code[position++] = 0x04;
            code[position++] = 0x40;
            for (int i = 0; i < enumCount; i++)
            {
                if (code.Length - position < 40) return -3;
                int tag = enumTags[i];
                position = PrimitiveBoxing.TestElement(code, position, 0, layout, tag);
                position = ReturnCase(code, position, BoxedEnums.Descriptor(tag));
            }
            code[position++] = 0x0b;
            return position;
        }

        private static int WriteAggregateTypes(byte[] code, int position, int[] objects, AggregateBoxPlan boxes)
        {
            if (code.Length - position < 12) return -3;
            int layout = AggregateBoxing.FindLayout(objects);
            position = AggregateBoxing.TestCarrier(code, position, 0, layout);
            code[position++] = 0x04;
            code[position++] = 0x40;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (code.Length - position < 32) return -3;
                int descriptor = boxes.Descriptor(i);
                position = AggregateBoxing.TestDescriptor(code, position, 0, layout, descriptor);
                position = ReturnCase(code, position, descriptor);
            }
            code[position++] = 0x0b;
            return position;
        }

        private bool Includes(int[] objects, int type)
        {
            if (anyClass) return true;
            if (receivers == null) return false;
            for (int candidate = type; candidate != 0; candidate = Parent(objects, candidate))
                if (receivers[candidate - FirstClass] != 0) return true;
            if (interfaceReceiver)
                for (int candidate = 0; candidate < objects[0]; candidate++)
                    if (receivers[candidate] != 0 && Implements(objects, type, FirstClass + candidate)) return true;
            return false;
        }

        private static int HeapCase(byte[] code, int position, int heap, int descriptor, PrimitiveArrayWasm arrayHeaps = null)
        {
            if (code.Length - position < 24) return -3;
            position = Local(code, position, 0x20, 0);
            code[position++] = 0xfb;
            code[position++] = 0x14; // ref.test non-null
            position = arrayHeaps == null ? WasmBinary.Signed(code, position, heap) :
                arrayHeaps.WriteHeap(code, position, 0, heap);
            return ReturnCase(code, position, descriptor);
        }

        private int BoxCases(BundleImages bundle, byte[] code, int position, int[] objects, int[] globals)
        {
            int layout = PrimitiveBoxing.Layout(objects);
            if (layout < 0) return layout;
            var identity = new int[2];
            for (int element = 0; element < 32; element++)
            {
                if ((boxedElements & (1 << element)) == 0) continue;
                int found = BundleConstraints.FindPrimitive(bundle, GenericScalar.Key(element), identity);
                if (found < 0) return found;
                if (found == 0) continue;
                int descriptor = RuntimeTypeTokens.BindIdentity(globals, identity[0], identity[1]);
                if (descriptor < 0) return descriptor;
                if (code.Length - position < 42) return -3;
                position = PrimitiveBoxing.TestType(code, position, 0, layout);
                code[position++] = 0x04;
                code[position++] = 0x40;
                position = PrimitiveBoxing.TestElement(code, position, 0, layout, element);
                position = ReturnCase(code, position, descriptor);
                code[position++] = 0x0b;
            }
            return position;
        }

        // Decision 0196: `if (ref.test heap (local 0)) { "\0trapMethod" = ordinal; unreachable }`. The host reads the
        // ordinal to name the trap, as for a trapped method body or dispatch site.
        private static int TrapCase(byte[] code, int position, int heap, int ordinal, int trapGlobal)
        {
            if (code.Length - position < 40) return -3;
            position = Local(code, position, 0x20, 0);
            code[position++] = 0xfb;
            code[position++] = 0x14; // ref.test non-null
            position = WasmBinary.Signed(code, position, heap);
            code[position++] = 0x04;
            code[position++] = 0x40;
            position = BranchWasm.Const(code, position, ordinal);
            code[position++] = 0x24; // global.set
            position = WasmBinary.Unsigned(code, position, trapGlobal);
            code[position++] = 0x00; // unreachable
            code[position++] = 0x0b;
            return position;
        }

        private static int ReturnCase(byte[] code, int position, int descriptor)
        {
            code[position++] = 0x04;
            code[position++] = 0x40;
            code[position++] = 0x23; // global.get
            position = WasmBinary.Unsigned(code, position, descriptor);
            code[position++] = 0x0f;
            code[position++] = 0x0b;
            return position;
        }
    }
}
