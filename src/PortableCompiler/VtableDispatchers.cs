using PeLibrary;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0148 item 3: the host calls a guest vtable slot it read from memory 0, as GDI+ calls a
    // managed IStream's Read. A slot is a table-2 index (decision 0078) of an address-taken function,
    // usually an [UnmanagedCallersOnly] static. For each word ABI among those targets the module
    // exports one dispatcher:
    //
    //   standardwasm:callback:<i32|void>(i32,...)   (i32 slot, i32 word...) -> i32 or ()
    //
    //   fn = table.get 2 (slot)
    //   for each distinct target signature T of this ABI:
    //     if (ref.test (ref T) fn) { box the words into T's parameters; call_ref T; unwrap; return }
    //   unreachable                      // no target of this ABI: a mismatched native call
    //
    // The whole body runs in try_table (catch_all) followed by unreachable: as in decision 0098, a
    // managed exception escaping into a native caller ends the launch (the CLR fail-fasts). The host
    // calls a dispatcher only synchronously, inside the import that is running (decision 0026).
    internal static class VtableDispatchers
    {
        internal const string Prefix = "standardwasm:callback:";

        // The ABI key of function f when every parameter crosses as x86 stack words and the result is an ABI
        // word: 1 + 2 * words + (returns ? 1 : 0), or 0. Arity 0 still yields a key.
        //
        // Decision 0207 amendment (lane C2): a 64-bit integer parameter (CsWin32's IStream.Seek(long dlibMove, ...),
        // behind WinForms' managed stream) is two stack words, low then high, as the x86 stdcall ABI pushes it. A
        // host caller passes the words it would push; the dispatcher recombines them for such a target.
        internal static int Key(int[] objects, int[] arities, int[] offsets, int[] signatures, int f)
        {
            int arity = arities[f], shape = offsets[f], words = 0;
            if (UnmanagedCallbackSignatures.AbiWord(objects, signatures[shape]) == 0) return 0;
            for (int i = 1; i <= arity; i++)
            {
                int count = Words(objects, signatures[shape + i]);
                if (count == 0) return 0;
                words += count;
            }
            if (words > UnmanagedCallbackSignatures.MaximumParameters) return 0;
            return 1 + 2 * words + (signatures[shape] != Void ? 1 : 0);
        }

        // The x86 stack words one parameter takes: 1 for an ABI word, 2 for a 64-bit integer, else 0.
        private static int Words(int[] objects, int type) =>
            type == I64 ? 2 : type != Void && UnmanagedCallbackSignatures.AbiWord(objects, type) != 0 ? 1 : 0;

        internal static int Arity(int key) => (key - 1) / 2;
        internal static bool Returns(int key) => ((key - 1) & 1) != 0;

        // The export name, without the prefix: i32(i32,i32) or void().
        internal static int WriteName(byte[] bytes, int used, int key)
        {
            used = Put(bytes, used, Prefix);
            used = Put(bytes, used, Returns(key) ? "i32(" : "void(");
            for (int i = 0; i < Arity(key); i++) used = Put(bytes, used, i == 0 ? "i32" : ",i32");
            return Put(bytes, used, ")");
        }

        internal static int NameLength(int key) => Prefix.Length + (Returns(key) ? 4 : 5) + 4 * Arity(key) - (Arity(key) > 0 ? 1 : 0) + 1;

        private static int Put(byte[] bytes, int used, string text)
        {
            for (int i = 0; i < text.Length; i++) bytes[used++] = (byte)text[i];
            return used;
        }

        internal static int Capacity(int candidates, int arity) => 64 + candidates * (48 + 24 * arity);

        // candidates[0..count) are representative target functions of this ABI with pairwise different
        // signatures; chains[i] is the carrier fixup chain of candidates[i]'s signature. Writes into the
        // module code directly (fixup positions are absolute, bodyStart 0).
        internal static int Write(byte[] code, int used, int[] objects, int key, int[] candidates, int[] chains, int count,
            int[] arities, int[] offsets, int[] signatures, FunctionPointerPlan plan)
        {
            int arity = Arity(key);
            int function = arity + 1; // the slot's funcref
            // Locals: the funcref, then one per candidate whose result is a wrapper (for ReadWord).
            int wrapped = 0;
            for (int c = 0; c < count; c++)
            {
                int result = signatures[offsets[candidates[c]]];
                if (result != Void && result != I32 && result != Native) wrapped++;
            }
            code[used++] = (byte)(1 + wrapped);
            code[used++] = 1; code[used++] = 0x70; // funcref
            int next = function + 1;
            var resultLocals = new int[count];
            for (int c = 0; c < count; c++)
            {
                int result = signatures[offsets[candidates[c]]];
                if (result == Void || result == I32 || result == Native) { resultLocals[c] = -1; continue; }
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, result);
                resultLocals[c] = next++;
            }

            // block $escaped; try_table (catch_all $escaped)
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x1f; code[used++] = 0x40; code[used++] = 1;
            code[used++] = 0x02; code[used++] = 0;
            used = Local(code, used, 0x20, 0);
            code[used++] = 0x25; code[used++] = FunctionPointerPlan.Table; // table.get 2
            used = Local(code, used, 0x21, function);
            for (int c = 0; c < count; c++)
            {
                int shape = offsets[candidates[c]];
                code[used++] = 0x02; code[used++] = 0x40; // block $next
                used = Local(code, used, 0x20, function);
                code[used++] = 0xfb; code[used++] = 0x14; // ref.test (ref T)
                used = WasmIndexFixups.WriteAt(code, used, 0, plan.Heads, chains[c]);
                code[used++] = 0x45; // i32.eqz
                code[used++] = 0x0d; code[used++] = 0; // br_if $next
                // Word w is local 1 + w (local 0 is the slot). A 64-bit parameter takes two words.
                for (int i = 0, word = 0; i < arities[candidates[c]]; i++)
                {
                    int type = signatures[shape + 1 + i];
                    if (type == I64)
                    {
                        used = Local(code, used, 0x20, 1 + word);
                        code[used++] = 0xad; // i64.extend_i32_u: the low word
                        used = Local(code, used, 0x20, 2 + word);
                        code[used++] = 0xad; // i64.extend_i32_u: the high word
                        code[used++] = 0x42; code[used++] = 32; // i64.const 32
                        code[used++] = 0x86; // i64.shl
                        code[used++] = 0x84; // i64.or
                        word += 2;
                        continue;
                    }
                    used = Local(code, used, 0x20, 1 + word);
                    if (type != I32 && type != Native) used = Gc(code, used, 0, type); // struct.new wrapper
                    word++;
                }
                used = Local(code, used, 0x20, function);
                code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (ref T)
                used = WasmIndexFixups.WriteAt(code, used, 0, plan.Heads, chains[c]);
                code[used++] = 0x14; // call_ref T
                used = WasmIndexFixups.WriteAt(code, used, 0, plan.Heads, chains[c]);
                if (resultLocals[c] >= 0)
                {
                    used = Local(code, used, 0x21, resultLocals[c]);
                    used = UnmanagedCallbackWasm.ReadWord(code, used, signatures[shape], resultLocals[c]);
                }
                code[used++] = 0x0f; // return
                code[used++] = 0x0b; // end $next
            }
            code[used++] = 0x00; // unreachable: no target of this ABI at the slot
            code[used++] = 0x0b; // end try_table
            code[used++] = 0x0b; // end block
            code[used++] = 0x00; // unreachable: a managed exception escaped (decision 0098)
            code[used++] = 0x0b;
            return used;
        }
    }
}
