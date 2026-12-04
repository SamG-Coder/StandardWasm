using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    internal static class ReferenceCastWasm
    {
        internal const int CheckedInterface = 1, ProvenInterface = 2;
        // Decision 0217: castclass/isinst System.EventArgs (EmitEventArgs). Distinct from Reinterpret below.
        internal const int EventArgsTest = 4;
        // Unsafe.As<T>(object) for a reference T (decision 0218): the CLR reinterprets without a check. The stack
        // value is re-typed with `ref.cast null` to T's representation (nothing for an eqref one), so a valid use
        // is exact (byte[] and bool[] share a vector, and no CLI test is needed); an object that is not a T, which
        // the CLR would silently mistype, traps instead.
        internal const int Reinterpret = 3;
        // castclass/isinst E[] for an unsealed reference element E (lane A, Stage 794, #232 row #2671: Array.IndexOf's
        // `array as object[]`). CLR arrays are covariant (a string[] is an object[]), but a Wasm array with mutable
        // elements is invariant, so only the exact E[] vector can be viewed as E[]. EmitCovariantVector passes that
        // vector (and null) and traps on any other array, which may be a covariant E[] the CLR would accept; a
        // non-array gives null (isinst) or InvalidCastException (castclass), as on the CLR.
        internal const int CovariantVector = 5;

        internal static int EmitCovariantVector(byte[] code, int used, int source, int target, int vector, bool cast)
        {
            int heap = WasmBinary.HeapType(vector);
            used = Local(code, used, 0x20, source);
            code[used++] = 0xfb;
            code[used++] = 21; // ref.test (ref null E[]): the exact vector, or null
            used = WasmBinary.Signed(code, used, heap);
            code[used++] = 0x04; code[used++] = 0x40; // if
            used = Copy(code, used, source, target, heap);
            code[used++] = 0x05; // else
            used = Local(code, used, 0x20, source);
            code[used++] = 0xfb;
            code[used++] = 20; // ref.test (ref array): another array, possibly a covariant E[]
            code[used++] = 0x6a;
            code[used++] = 0x04; code[used++] = 0x40;
            code[used++] = 0x00; // unreachable: never a guessed answer
            code[used++] = 0x0b;
            if (cast)
            {
                used = Const(code, used, 1);
                used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.InvalidCastTag);
            }
            code[used++] = 0xd0; // ref.null E[]
            used = WasmBinary.Signed(code, used, heap);
            used = Local(code, used, 0x21, target);
            code[used++] = 0x0b;
            return used;
        }
        internal static int Emit(byte[] code, int used, int source, int target, int type, bool cast)
        {
            int heap = WasmBinary.HeapType(type);
            // The nullable test accepts a null cast and keeps an isinst result
            // null. Test first so a wrong type can raise a managed exception.
            used = Local(code, used, 0x20, source);
            code[used++] = 0xfb;
            code[used++] = 21; // ref.test (ref null T)
            used = WasmBinary.Signed(code, used, heap);
            if (cast)
            {
                code[used++] = 0x45; // i32.eqz
                used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.InvalidCastTag);
                return Copy(code, used, source, target, heap);
            }

            code[used++] = 0x04; // if
            code[used++] = 0x40;
            used = Copy(code, used, source, target, heap);
            code[used++] = 0x05; // else
            code[used++] = 0xd0; // ref.null T
            used = WasmBinary.Signed(code, used, heap);
            used = Local(code, used, 0x21, target);
            code[used++] = 0x0b;
            return used;
        }

        // Decision 0217: castclass/isinst System.EventArgs. An EventArgs value is eqref holding either the compiler-owned
        // EventArgs struct (new EventArgs(), EventArgs.Empty) or an instance of a class layout deriving from CoreLib's
        // EventArgs layout, whose heap every subclass extends. `eventArgsClass` is that layout, or 0 when no subclass
        // was registered. Null passes castclass and stays null for isinst; anything else raises InvalidCastException
        // (castclass) or gives null (isinst), as on the CLR.
        internal static int EmitEventArgs(byte[] code, int used, int source, int target, int eventArgsClass, bool cast)
        {
            used = Local(code, used, 0x20, source);
            code[used++] = 0xfb;
            code[used++] = 21; // ref.test (ref null EventArgs): null passes
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(PeLibrary.ObjectLayouts.EventArgsReference));
            if (eventArgsClass != 0)
            {
                used = Local(code, used, 0x20, source);
                code[used++] = 0xfb;
                code[used++] = 20; // ref.test (ref EventArgs class): every subclass
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(eventArgsClass));
                code[used++] = 0x72; // i32.or
            }
            if (cast)
            {
                code[used++] = 0x45; // i32.eqz
                used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.InvalidCastTag);
                used = Local(code, used, 0x20, source);
            }
            else
            {
                code[used++] = 0x04; // if (result eqref)
                code[used++] = 0x6d;
                used = Local(code, used, 0x20, source);
                code[used++] = 0x05; // else
                code[used++] = 0xd0; // ref.null none
                code[used++] = StackSpillWasm.NullRef;
                code[used++] = 0x0b;
            }
            return Local(code, used, 0x21, target);
        }

        internal static int EmitInterface(byte[] code, int used, int source, int target, int type, bool cast,
            int bodyStart, RuntimeInterfaceTests tests)
        {
            // Interface locals use eqref. Keep the original reference when
            // the membership test succeeds, including a null cast.
            used = Local(code, used, 0x20, source);
            used = tests.Call(code, used, bodyStart, type);
            if (cast)
            {
                code[used++] = 0x45; // i32.eqz
                used = ExceptionTagsWasm.ThrowIf(code, used, ExceptionTagsWasm.InvalidCastTag);
            }
            else
            {
                code[used++] = 0x04; // if (result eqref)
                code[used++] = 0x6d;
            }
            used = Local(code, used, 0x20, source);
            if (!cast)
            {
                code[used++] = 0x05; // else
                code[used++] = 0xd0; // ref.null none
                code[used++] = StackSpillWasm.NullRef;
                code[used++] = 0x0b;
            }
            return Local(code, used, 0x21, target);
        }

        private static int Copy(byte[] code, int used, int source, int target, int heap)
        {
            used = Local(code, used, 0x20, source);
            code[used++] = 0xfb;
            code[used++] = 23; // ref.cast (ref null T)
            used = WasmBinary.Signed(code, used, heap);
            return Local(code, used, 0x21, target);
        }
    }
}
