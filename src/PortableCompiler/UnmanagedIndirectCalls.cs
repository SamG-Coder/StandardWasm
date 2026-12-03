using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0148: `calli` with an unmanaged calling convention whose operands are all ABI words.
    //
    //   [arguments, pointer] -> [result]
    //   pointer < table.size 2 : call_indirect (carrier) 2     a guest [UnmanagedCallersOnly] slot
    //   otherwise              : call native-call/<abi>(pointer, word...)   a host token
    //
    // Table-2 slots are small; host tokens (the COM registry's and the dynamic-library host's) start at
    // 0x10000000, so the pointer value alone says where the callee lives. A guest target keeps its
    // lowered managed signature (decision 0098), which equals the call site's, so its branch passes the
    // operands unchanged; the host branch passes one-word wrappers as their words (decision 0107).
    internal static class UnmanagedIndirectCalls
    {
        private const int ImportOwner = -7;
        internal const byte Stdcall = 0x02, Platform = 0x09;

        // The unmanaged convention byte of a StandAloneSig method blob, or 0 for any other convention.
        internal static int Convention(byte[] image, int[] heaps, int blob)
        {
            if (blob < 1 || blob >= heaps[1]) return 0;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int length = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (length < 1 || length > limit - next[0]) return 0;
            int convention = image[next[0]];
            return convention == Stdcall || convention == Platform ? convention : 0;
        }

        // Whether types[0..arity] (result first, as SignatureTypes.Read returns them) all cross as words.
        internal static bool IsWordShape(int[] objects, int[] types, int arity)
        {
            if (arity > UnmanagedCallbackSignatures.MaximumParameters ||
                UnmanagedCallbackSignatures.AbiWord(objects, types[0]) == 0) return false;
            for (int i = 1; i <= arity; i++)
                if (types[i] == Void || UnmanagedCallbackSignatures.AbiWord(objects, types[i]) == 0) return false;
            return true;
        }

        // standardwasm:native-call/<stdcall|platform>:<i32|void>(i32,...): (i32 pointer, i32 word...) -> i32 or ().
        internal static int RegisterImport(NativeImportTable imports, int convention, int arity, bool returns)
        {
            int row = (convention == Stdcall ? 0 : 1) + 2 * (returns ? 1 : 0) + 4 * arity;
            int existing = imports.Find(ImportOwner, row + 1);
            if (existing >= 0) return existing;
            var name = new byte[24 + 4 * arity];
            int length = Put(name, 0, convention == Stdcall ? "stdcall:" : "platform:");
            length = Put(name, length, returns ? "i32(" : "void(");
            for (int i = 0; i < arity; i++) length = Put(name, length, i == 0 ? "i32" : ",i32");
            length = Put(name, length, ")");
            var types = new byte[arity + 1];
            for (int i = 0; i <= arity; i++) types[i] = 0x7f;
            byte[] module = NativeImportTable.Ascii("standardwasm:native-call");
            return imports.Add(ImportOwner, row + 1, module, module.Length, name, length, types, arity + 1,
                returns ? 0x7f : 0);
        }

        private static int Put(byte[] bytes, int used, string text)
        {
            for (int i = 0; i < text.Length; i++) bytes[used++] = (byte)text[i];
            return used;
        }

        // pointer < table.size 2 (the split condition), with the pointer in local `pointer`.
        internal static int WriteGuestTest(byte[] code, int used, int pointer)
        {
            used = Local(code, used, 0x20, pointer);
            code[used++] = 0xfc; code[used++] = 16; code[used++] = FunctionPointerPlan.Table; // table.size 2
            code[used++] = 0x49; // i32.lt_u
            return used;
        }
    }
}
