using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #273: CoreLib's read-only fixed strings, such as TextInfo.ToLowerAsciiInvariant's
    // fixed (char* pSource = s). Decision 0077's frame-owned copy is exact only when nothing
    // writes through the pointer, because CoreLib's writes are intentional (decision 0111).
    // This pass lowers the direct String.GetPinnableReference/GetRawStringData call to
    // PinString only when that is proved from the records:
    //
    //   call pin; stloc P                      P is the pinned char& local
    //   ldloc P; conv.u; stloc p               the only read of P; p is a plain local
    //   ldc.i4.0; conv.u; stloc P              optional unpins of P
    //   ldloc p; [index; [conv.i|conv.u]; [ldc k; mul]; add | ldc k; add]; ldind.*
    //                                          every read of p is an indirect load
    //
    // p has exactly one store (the conv.u above, which Roslyn's null branch also reaches with
    // a zero address) and is never address-taken, so the pointer neither escapes nor is
    // written through. Anything else keeps the call, and with it the existing -2 diagnostic.
    internal static class ReadOnlyStringPins
    {
        internal static void Lower(byte[] image, int[] heaps, int[] layout, int[] records, int[] pinned,
            int parameters, int locals, int[] clauses)
        {
            if (clauses.Length != 0) return;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) return;
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Character) continue;
                int local = parameters + i;
                int pin = -1;
                for (int slot = 0; slot < records.Length; slot += Width)
                {
                    if (records[slot] != Call || records[slot + 3] != 0 ||
                        !FreshStringPins.IsRawStringData(image, heaps, layout, counts, first, records[slot + 1])) continue;
                    int store = Next(records, slot);
                    if (store >= 0 && records[store] == Store && records[store + 1] == local)
                    {
                        if (pin >= 0) { pin = -1; break; } // one pin site per local
                        pin = slot;
                    }
                }
                if (pin < 0 || !ProveReadOnly(records, local, Next(records, pin))) continue;
                records[pin] = PinString;
                records[pin + 1] = 0;
                records[pin + 3] = 1; // the CLR dereferences a null receiver
            }
        }

        private static bool ProveReadOnly(int[] records, int local, int pinStore)
        {
            int pointer = -1;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (slot == pinStore || records[slot + 1] != local) continue;
                int kind = records[slot];
                if (kind == FrameAddress) return false;
                if (kind == Store)
                {
                    // An unpin: ldc.i4.0; conv.u; stloc P.
                    int convert = Previous(records, slot), zero = convert >= 0 ? Previous(records, convert) : -1;
                    if (convert < 0 || zero < 0 || records[convert] != ConvertInteger || records[convert + 1] != 0xe0 ||
                        records[zero] != Constant || records[zero + 1] != 0) return false;
                    continue;
                }
                if (kind != Load || pointer >= 0) return false;
                int conversion = Next(records, slot);
                int save = conversion >= 0 ? Next(records, conversion) : -1;
                if (conversion < 0 || records[conversion] != ConvertInteger || records[conversion + 1] != 0xe0 ||
                    save < 0 || records[save] != Store || records[save + 1] == local) return false;
                pointer = records[save + 1];
                for (int other = 0; other < records.Length; other += Width)
                {
                    if (records[other + 1] != pointer) continue;
                    int use = records[other];
                    if (use == FrameAddress || use == Store && other != save) return false;
                    if (use == Load && !ReadsThrough(records, other)) return false;
                }
            }
            return pointer >= 0;
        }

        // ldloc p, then an optional element offset, then ldind.
        private static bool ReadsThrough(int[] records, int load)
        {
            int at = Next(records, load);
            if (at < 0) return false;
            if (records[at] == LoadIndirect) return true;
            if (records[at] == Constant)
            {
                int add = Next(records, at);
                return add >= 0 && records[add] == Binary && records[add + 1] == 0x6a && IsLoadIndirect(records, Next(records, add));
            }
            if (records[at] != Load) return false;
            at = Next(records, at);
            if (at >= 0 && records[at] == ConvertInteger && (records[at + 1] == 0xd3 || records[at + 1] == 0xe0))
                at = Next(records, at);
            if (at >= 0 && records[at] == Constant)
            {
                int multiply = Next(records, at);
                if (multiply < 0 || records[multiply] != Binary || records[multiply + 1] != 0x6c) return false;
                at = Next(records, multiply);
            }
            return at >= 0 && records[at] == Binary && records[at + 1] == 0x6a && IsLoadIndirect(records, Next(records, at));
        }

        private static bool IsLoadIndirect(int[] records, int slot) => slot >= 0 && records[slot] == LoadIndirect;

        // Records run in order without exception clauses; next holds the following pc.
        private static int Next(int[] records, int slot)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length ? next : -1;
        }

        private static int Previous(int[] records, int slot)
        {
            for (int at = slot - Width; at >= 0; at -= Width)
            {
                if (records[at] == 0) continue;
                return Next(records, at) == slot ? at : -1;
            }
            return -1;
        }
    }
}
