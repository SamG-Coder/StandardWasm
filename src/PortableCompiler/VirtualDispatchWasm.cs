namespace PortableCompiler
{
    internal static class VirtualDispatchWasm
    {
        internal static int Arm(byte[] code, int used, int type, int targetReceiver, int target, int arity) =>
            ArmHeap(code, used, WasmBinary.HeapType(type), targetReceiver, target, arity);

        internal static int ArmHeap(byte[] code, int used, int heap, int targetReceiver, int target, int arity,
            PrimitiveArrayWasm arrayHeaps = null)
        {
            used = BranchWasm.Local(code, used, 0x20, 0);
            code[used++] = 0xfb;
            code[used++] = 20; // ref.test (ref T)
            used = arrayHeaps == null ? WasmBinary.Signed(code, used, heap) : arrayHeaps.WriteHeap(code, used, 0, heap);
            code[used++] = 0x04; // if
            code[used++] = 0x40; // empty block
            used = BranchWasm.Local(code, used, 0x20, 0);
            if (targetReceiver != PeLibrary.ObjectLayouts.ObjectReference)
            {
                code[used++] = 0xfb;
                code[used++] = 22; // ref.cast (ref T)
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(targetReceiver));
            }
            used = TailCall(code, used, target, arity);
            code[used++] = 0x0b; // end if
            return used;
        }

        // Lane A (Stage 796): a receiver of `type` (or a subclass) whose case failed at a trapped site records the site's
        // ordinal in "\0trapMethod" and traps, ahead of any base-class arm that would otherwise accept it.
        internal static int TrapArm(byte[] code, int used, int type, int ordinal, int trapGlobal)
        {
            used = BranchWasm.Local(code, used, 0x20, 0);
            code[used++] = 0xfb;
            code[used++] = 20; // ref.test (ref T)
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
            code[used++] = 0x04; // if
            code[used++] = 0x40;
            used = BranchWasm.Const(code, used, ordinal);
            code[used++] = 0x24; // global.set "\0trapMethod"
            used = WasmBinary.Unsigned(code, used, trapGlobal);
            code[used++] = 0x00; // unreachable
            code[used++] = 0x0b;
            return used;
        }

        // Lane C2 (#329): if the receiver is a primitive box whose tag names an enum (BoxedEnums), record the
        // site's trap ordinal in "\0trapMethod" and trap. Every other receiver continues to the arms.
        internal static int EnumGuard(byte[] code, int used, int boxLayout, int ordinal, int trapGlobal)
        {
            used = PrimitiveBoxing.TestType(code, used, 0, boxLayout);
            code[used++] = 0x04; // if: a primitive box
            code[used++] = 0x40;
            used = PrimitiveBoxing.TestEnum(code, used, 0, boxLayout);
            code[used++] = 0x04; // if: its tag names an enum
            code[used++] = 0x40;
            // Ordinal 0 (Stage 900: an untrapped site whose formatters cover every boxed enum) stops without a record.
            if (ordinal != 0)
            {
                used = BranchWasm.Const(code, used, ordinal);
                code[used++] = 0x24; // global.set "\0trapMethod"
                used = WasmBinary.Unsigned(code, used, trapGlobal);
            }
            code[used++] = 0x00; // unreachable
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        internal static int DescriptorArm(byte[] code, int used, RuntimeReflectionPlan reflection)
        {
            used = BranchWasm.Local(code, used, 0x20, 0);
            code[used++] = 0xfb;
            code[used++] = 20; // ref.test for the linker-owned Type descriptor heap
            used = WasmIndexFixups.Write(code, used, 0, reflection.HeapFixups);
            code[used++] = 0x04;
            code[used++] = 0x40;
            used = BranchWasm.Local(code, used, 0x20, 0);
            code[used++] = 0x12; // return_call
            used = WasmIndexFixups.Write(code, used, 0, reflection.TypeNameFixups);
            code[used++] = 0x0b;
            return used;
        }

        // A Type descriptor at a root Equals or GetHashCode site tail-calls the root Object body, whose
        // receiver is the untyped Object reference, so no cast is needed (#453).
        internal static int DescriptorRootArm(byte[] code, int used, RuntimeReflectionPlan reflection, int target, int arity)
        {
            used = BranchWasm.Local(code, used, 0x20, 0);
            code[used++] = 0xfb;
            code[used++] = 20; // ref.test for the linker-owned Type descriptor heap
            used = WasmIndexFixups.Write(code, used, 0, reflection.HeapFixups);
            code[used++] = 0x04;
            code[used++] = 0x40;
            used = BranchWasm.Local(code, used, 0x20, 0);
            used = TailCall(code, used, target, arity);
            code[used++] = 0x0b;
            return used;
        }

        // underlying: the arm also accepts an enum box whose underlying element is `element` (BoxedEnums: the tag's low
        // bits), at sites where the enum's member is the primitive's own (BoxedEnums.DelegatesToUnderlying).
        internal static int BoxArm(byte[] code, int used, int boxLayout, int element, int valueLayout, int target, int arity,
            bool underlying = false)
        {
            used = PrimitiveBoxing.TestType(code, used, 0, boxLayout);
            code[used++] = 0x04;
            code[used++] = 0x40;
            used = underlying ? PrimitiveBoxing.TestUnderlyingElement(code, used, 0, boxLayout, element)
                : PrimitiveBoxing.TestElement(code, used, 0, boxLayout, element);
            code[used++] = 0x04;
            code[used++] = 0x40;
            // Primitive methods use the existing read-only value receiver ABI.
            // The original box remains unchanged and retains its identity.
            used = PrimitiveBoxing.Payload(code, used, 0, element, boxLayout);
            used = BranchWasm.Gc(code, used, 0, valueLayout); // struct.new
            used = TailCall(code, used, target, arity);
            code[used++] = 0x0b;
            code[used++] = 0x0b;
            return used;
        }

        private static int TailCall(byte[] code, int used, int target, int arity)
        {
            for (int argument = 1; argument < arity; argument++)
                used = BranchWasm.Local(code, used, 0x20, argument);
            code[used++] = 0x12; // return_call
            return WasmBinary.Unsigned(code, used, target);
        }
    }
}
