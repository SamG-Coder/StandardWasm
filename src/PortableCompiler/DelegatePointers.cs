using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0125: Marshal.GetFunctionPointerForDelegate<TDelegate> as a retained host token.
    //
    // CoreLib's generic overload boxes the delegate and calls the non-generic one, whose CoreCLR
    // implementation creates a native-callable stub. A browser launch has no native code, so the
    // instantiation's body is replaced when TDelegate's Invoke crosses as decision 0107 words:
    //
    //   ldarg.0; brtrue L; ldstr "d"; newobj ArgumentNullException(string); throw
    //   L: ldarg.0; retain_K(d); ret
    //
    // `retain_K(K d) -> i32` passes the delegate and the key's entry funcref to the host import
    // `standardwasm:callbacks/retain:<abi>`, which keeps both for the launch and returns a token.
    // `entry_K(K d, word...) -> word` boxes the words into the Invoke parameter types, invokes the
    // delegate through the key's invoke helper (decision 0091), and unwraps the result. As in
    // decision 0098, an exception escaping the entry is a trap: the CLR fail-fasts when a managed
    // exception reaches a native caller of a reverse P/Invoke stub.
    //
    // Only the generic overload is lowered. The non-generic one receives a Delegate whose type is
    // known only at run time, so it keeps its CoreLib body and its diagnostic.
    internal sealed class DelegatePointerPlan
    {
        internal int[] Keys = new int[4];
        internal int[] Retains = new int[4]; // retain_K function index
        internal int Count;

        internal int Find(int key)
        {
            for (int i = 0; i < Count; i++)
                if (Keys[i] == key) return Retains[i];
            return -1;
        }

        internal void Add(int key, int retain)
        {
            if (Count == Keys.Length)
            {
                Keys = Grow(Keys);
                Retains = Grow(Retains);
            }
            Keys[Count] = key;
            Retains[Count] = retain;
            Count++;
        }

        private static int[] Grow(int[] values)
        {
            var grown = new int[values.Length * 2];
            for (int i = 0; i < values.Length; i++) grown[i] = values[i];
            return grown;
        }
    }

    internal static class DelegatePointers
    {
        internal const int RecordCount = 8, MaximumStack = 2;
        private const int ImportOwner = -6;
        private static readonly byte[] GenericSignature = { 0x10, 1, 1, 0x18, 0x1e, 0 };

        // Whether MethodDef row is CoreLib's `static native int Marshal.GetFunctionPointerForDelegate<TDelegate>(TDelegate)`.
        internal static bool IsGenericPointer(byte[] image, int[] layout, int[] heaps, int row)
        {
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetFunctionPointerForDelegate") ||
                (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x2010) != 0x10 || !HasSignature(image, layout, heaps, row))
                return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first,
                    ObjectLayouts.Owner(image, heaps, layout, row, false), "System.Runtime.InteropServices", "Marshal");
        }

        private static bool HasSignature(byte[] image, int[] layout, int[] heaps, int row)
        {
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob <= 0 || blob > heaps[1] - GenericSignature.Length - 1) return false;
            int start = heaps[0] + blob;
            if (image[start++] != GenericSignature.Length) return false;
            for (int i = 0; i < GenericSignature.Length; i++)
                if (image[start + i] != GenericSignature[i]) return false;
            return true;
        }

        // Whether every Invoke parameter is one ABI word and the result is a word or void
        // (UnmanagedCallbackSignatures.AbiWord). WNDPROC (HWND, uint, WPARAM, LPARAM) -> LRESULT qualifies.
        internal static bool HasWordSignature(int[] objects, int key)
        {
            if (!DelegateShapes.IsKey(key)) return false;
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            if (count < 0 || count > UnmanagedCallbackSignatures.MaximumParameters ||
                UnmanagedCallbackSignatures.AbiWord(objects, DelegateShapes.InvokeResult(objects, key)) == 0) return false;
            for (int i = 0; i < count; i++)
            {
                int type = DelegateShapes.InvokeParameter(objects, key, i);
                if (type == Void || UnmanagedCallbackSignatures.AbiWord(objects, type) == 0) return false;
            }
            return true;
        }

        // retain:<result>(<words>), for example retain:i32(i32,i32,i32,i32) for WNDPROC. The name
        // tells the host the entry's ABI; the import itself is (anyref delegate, funcref entry) -> i32 token.
        internal static int RegisterImport(NativeImportTable imports, int[] objects, int key)
        {
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            bool returns = DelegateShapes.InvokeResult(objects, key) != Void;
            var name = new byte[16 + 4 * count];
            int length = Put(name, 0, returns ? "retain:i32(" : "retain:void(");
            for (int i = 0; i < count; i++) length = Put(name, length, i == 0 ? "i32" : ",i32");
            length = Put(name, length, ")");
            byte[] module = NativeImportTable.Ascii("standardwasm:callbacks");
            return imports.Add(ImportOwner, 2 * count + (returns ? 1 : 0), module, module.Length, name, length,
                new byte[] { 0x6e, 0x70 }, 2, 0x7f);
        }

        private static int Put(byte[] bytes, int used, string text)
        {
            for (int i = 0; i < text.Length; i++) bytes[used++] = (byte)text[i];
            return used;
        }

        // The entry's signature: ABI result, the delegate, then one ABI word per Invoke parameter.
        internal static void EntrySignature(int[] objects, int key, int[] entry)
        {
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            entry[0] = UnmanagedCallbackSignatures.AbiWord(objects, DelegateShapes.InvokeResult(objects, key));
            entry[1] = key;
            for (int i = 0; i < count; i++)
                entry[i + 2] = UnmanagedCallbackSignatures.AbiWord(objects, DelegateShapes.InvokeParameter(objects, key, i));
        }

        internal static int EntryCapacity(int[] objects, int key) =>
            64 + 16 * DelegateShapes.InvokeParameterCount(objects, key);

        // Locals: 0 = delegate, 1..n = ABI words, n + 1 = the lowered result. `invoke` is the
        // absolute index of the key's invoke helper, (K closure, p1..pn) -> r. The host retains
        // only non-null delegates, so the helper's non-null closure precondition holds.
        internal static int WriteEntry(byte[] code, int used, int[] objects, int key, int invoke)
        {
            int count = DelegateShapes.InvokeParameterCount(objects, key);
            int resultType = DelegateShapes.InvokeResult(objects, key);
            bool returns = resultType != Void;
            int result = count + 1;
            if (returns)
            {
                code[used++] = 1;
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, resultType);
            }
            else code[used++] = 0;

            // block $escaped; try_table (catch_all $escaped)
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x1f; code[used++] = 0x40; code[used++] = 1;
            code[used++] = 0x02; code[used++] = 0; // catch_all -> $escaped
            used = Local(code, used, 0x20, 0);
            for (int i = 0; i < count; i++)
            {
                int type = DelegateShapes.InvokeParameter(objects, key, i);
                used = Local(code, used, 0x20, i + 1);
                if (type != I32 && type != Native) used = Gc(code, used, 0, type); // struct.new wrapper
            }
            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, invoke);
            if (returns)
            {
                used = Local(code, used, 0x21, result);
                used = UnmanagedCallbackWasm.ReadWord(code, used, resultType, result);
            }
            code[used++] = 0x0f; // return the ABI word
            code[used++] = 0x0b; // end try_table
            code[used++] = 0x0b; // end block
            // An escaping managed exception ends the launch (decision 0098): no managed catch or
            // finally in the native caller's managed frames may observe it.
            code[used++] = 0x00; // unreachable
            code[used++] = 0x0b;
            return used;
        }

        internal const int RetainCapacity = 24;

        // retain_K(K d) -> i32: retain(d, table.get 2 entrySlot). `retain` is the absolute import index.
        internal static int WriteRetain(byte[] code, int used, int entrySlot, int retain)
        {
            code[used++] = 0; // no locals
            used = Local(code, used, 0x20, 0);
            used = UnmanagedCallbackWasm.LoadEntry(code, used, entrySlot);
            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, retain);
            code[used++] = 0x0b;
            return used;
        }

        // The pre-linked body of GetFunctionPointerForDelegate<K>(K d). `self` is this function (its
        // signature gives CallNative's operand shape), `retain` the absolute index of retain_K,
        // `literal` the UTF-16 "d" in the literal pool and `constructor` ArgumentNullException(string).
        // The CLR's ArgumentNullException.ThrowIfNull(d) raises the same exception, with ParamName "d".
        internal static void Records(int[] records, int self, int retain, int literal, int constructor)
        {
            int pc = 0;
            pc = Put(records, pc, BranchIl.Load, 0, 0);
            pc = Put(records, pc, BranchIl.Conditional, 5, 0); // brtrue: a delegate to retain
            pc = Put(records, pc, BranchIl.LoadNativeMessage, literal, 1);
            pc = Put(records, pc, BranchIl.NewObject, constructor, 0);
            pc = Put(records, pc, BranchIl.ThrowNull, 0, 0);
            pc = Put(records, pc, BranchIl.Load, 0, 0);
            pc = Put(records, pc, BranchIl.CallNative, self, retain);
            Put(records, pc, BranchIl.Return, 0, 0);
        }

        private static int Put(int[] records, int pc, int kind, int operand, int extra)
        {
            int slot = pc * BranchIl.Width;
            records[slot] = kind;
            records[slot + 1] = operand;
            records[slot + 2] = pc + 1;
            records[slot + 3] = extra;
            return pc + 1;
        }
    }
}
