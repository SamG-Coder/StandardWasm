using PeLibrary;

namespace PortableCompiler
{
    // Decision 0208: CoreLib's Marshal.GetExceptionForHRInternal(int errorCode, IntPtr errorInfo) asks the runtime,
    // through a QCall that writes an ObjectHandleOnStack, for the exception an HRESULT stands for. A Wasm module has no
    // runtime to ask, so the method gets a pre-linked body that asks the host (hresult-exceptions.mjs, recorded from
    // the x86 CLR) instead:
    //
    //   0       ldarg 0; ldarg 1; HResultCall Kind(hr, errorInfo)    [] -> [kind]
    //   3..     dup; ldc kind_i; beq target_i        (i < n - 1; the last kind falls through)
    //   target  pop; [ldnull]; ldarg 0; HResultMessage(hr) [; ldarg 0]; newobj T_i::.ctor(...)
    //           dup; ldarg 0; HResultCall Code(hr); call Exception::set_HResult; ret
    //
    // Kind is an index into Types. The host names an HRESULT whose recorded type is not listed, and an errorInfo
    // other than 0 or -1 (an IErrorInfo, which a launch doesn't model), as a host error rather than approximating.
    // Message and Code are the CLR's recorded Message and HResult (Code differs from the HRESULT for 3 entries).
    internal static class ExceptionsForHResults
    {
        // Kind index -> CoreLib type. Every type takes (string message), except COMException (string message,
        // int errorCode) and ArgumentOutOfRangeException (string paramName = null, string message): their
        // one-string constructors set the name, not the message. ObjectDisposedException, whose message
        // depends on ObjectName, is left out. So is FileNotFoundException: its Message override reaches
        // FileLoadException.FormatFileLoadExceptionMessage, a StringHandleOnStack QCall that isn't lowered yet.
        internal static readonly string[] Namespaces =
        {
            "System.Runtime.InteropServices", "System", "System", "System", "System", "System", "System", "System",
            "System", "System", "System.IO", "System.IO", "System", "System", "System", "System", "System",
            "System", "System", "System"
        };
        internal static readonly string[] Types =
        {
            "COMException", "ArgumentException", "ArgumentOutOfRangeException", "InvalidCastException",
            "NullReferenceException", "NotImplementedException", "NotSupportedException", "OutOfMemoryException",
            "InvalidOperationException", "UnauthorizedAccessException", "DirectoryNotFoundException", "IOException", "FormatException", "OverflowException",
            "DivideByZeroException", "IndexOutOfRangeException", "PlatformNotSupportedException", "Exception",
            "SystemException", "OperationCanceledException"
        };
        internal const int ComException = 0, ArgumentOutOfRange = 2;
        internal const int MaximumStack = 5;
        private const int ImportOwner = -9;

        // CoreLib's `static Exception Marshal.GetExceptionForHRInternal(int, IntPtr)`, the one with the QCall.
        internal static bool IsTarget(byte[] image, int[] layout, int[] heaps, int row)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "GetExceptionForHRInternal"))
                return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob <= 0 || blob > heaps[1] - 8) return false;
            int at = heaps[0] + blob;
            // MethodDefSig: length 5, default convention, 2 parameters, CLASS Exception (any coded token), I4, I.
            if (image[at] < 5 || image[at + 1] != 0 || image[at + 2] != 2 || image[at + 3] != 0x12) return false;
            int end = at + 1 + image[at];
            if (image[end - 2] != 0x08 || image[end - 1] != 0x18) return false;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int marshal = ObjectLayouts.FindTypeDefinition(image, heaps, layout, "System.Runtime.InteropServices", "Marshal");
            return marshal > 0 && ObjectLayouts.Owner(image, heaps, layout, row, false) == marshal;
        }

        // Method signatures (II.23.2.1): instance void (string), (string, int) or (string, string); and
        // instance void set_HResult(int).
        private static readonly byte[] MessageSignature = { 0x20, 1, 1, 0x0e };
        private static readonly byte[] CodeSignature = { 0x20, 2, 1, 0x0e, 0x08 };
        private static readonly byte[] NamedSignature = { 0x20, 2, 1, 0x0e, 0x0e };
        internal static readonly byte[] SetterSignature = { 0x20, 1, 1, 0x08 };

        internal static byte[] ConstructorSignature(int kind) =>
            kind == ComException ? CodeSignature : kind == ArgumentOutOfRange ? NamedSignature : MessageSignature;

        // The MethodDef row named `name` on TypeDef `type` whose signature blob is exactly `signature`, or 0.
        internal static int FindMethod(byte[] image, int[] heaps, int[] layout, int type, string name, byte[] signature)
        {
            var range = new int[2];
            if (ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
            for (int method = range[0]; method < range[1]; method++)
            {
                if (!ImageBytes.MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), name)) continue;
                int blob = MethodDefinitions.ReadColumn(image, layout, method, 4);
                if (blob <= 0 || blob >= heaps[1]) continue;
                int at = heaps[0] + blob;
                if (image[at] != signature.Length) continue;
                bool same = true;
                for (int i = 0; i < signature.Length && same; i++) same = image[at + 1 + i] == signature[i];
                if (same) return method;
            }
            return 0;
        }

        internal static int RecordCount => 3 + 3 * (Types.Length - 1) + 12 * Types.Length;

        // native:standardwasm.hresult!Kind(i32 hr, i32 errorInfo) -> i32, !Code(i32 hr) -> i32,
        // !Length(i32 hr) -> i32 and !Unit(i32 hr, i32 index) -> i32 (a UTF-16 code unit). Returns the four
        // table entries (relative to the native base) in imports[0..3].
        internal static void RegisterImports(NativeImportTable natives, int[] imports)
        {
            imports[0] = Register(natives, 1, "Kind", 2);
            imports[1] = Register(natives, 2, "Code", 1);
            imports[2] = Register(natives, 3, "Length", 1);
            imports[3] = Register(natives, 4, "Unit", 2);
        }

        private static int Register(NativeImportTable natives, int row, string name, int arity)
        {
            int existing = natives.Find(ImportOwner, row);
            if (existing >= 0) return existing;
            byte[] module = NativeImportTable.Ascii("native:standardwasm.hresult");
            byte[] entry = NativeImportTable.Ascii(name);
            var types = new byte[arity];
            for (int i = 0; i < arity; i++) types[i] = 0x7f;
            return natives.Add(ImportOwner, row, module, module.Length, entry, entry.Length, types, arity, 0x7f);
        }

        // constructors[i] is T_i's constructor (function index), setHResult Exception::set_HResult, and
        // kind/code/length/unit the absolute function indices of the imports.
        internal static void Records(int[] records, int[] constructors, int setHResult, int kind, int code, int length, int unit)
        {
            int n = Types.Length, pc = 0;
            pc = Put(records, pc, BranchIl.Load, 0, 0);
            pc = Put(records, pc, BranchIl.Load, 1, 0);
            pc = Put(records, pc, BranchIl.HResultCall, kind, 2);
            int chain = pc, cases = chain + 3 * (n - 1);
            for (int i = 0; i < n - 1; i++)
            {
                pc = Put(records, pc, BranchIl.Dup, 0, 0);
                pc = Put(records, pc, BranchIl.Constant, i, 0);
                pc = Put(records, pc, BranchIl.Conditional, cases + CaseStart(i), 0x46); // beq: i32.eq
            }
            for (int i = 0; i < n; i++)
            {
                pc = Put(records, pc, BranchIl.Pop, 0, 0);
                if (i == ArgumentOutOfRange) pc = Put(records, pc, BranchIl.NullLiteral, 0, 0);
                pc = Put(records, pc, BranchIl.Load, 0, 0);
                pc = Put(records, pc, BranchIl.HResultMessage, length, unit);
                if (i == ComException) pc = Put(records, pc, BranchIl.Load, 0, 0);
                pc = Put(records, pc, BranchIl.NewObject, constructors[i], 0);
                pc = Put(records, pc, BranchIl.Dup, 0, 0);
                pc = Put(records, pc, BranchIl.Load, 0, 0);
                pc = Put(records, pc, BranchIl.HResultCall, code, 1);
                pc = Put(records, pc, BranchIl.Call, setHResult, 0);
                pc = Put(records, pc, BranchIl.Return, 0, 0);
            }
            // Unused trailing records stay Nop-free zeros: decoding treats kind 0 as an operand byte.
        }

        // The record offset of case i within the case block: every case has 9 records, plus one for
        // ArgumentOutOfRangeException's null and one for COMException's error code.
        private static int CaseStart(int i)
        {
            int start = 9 * i;
            if (i > ArgumentOutOfRange) start++;
            if (i > ComException) start++;
            return start;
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
