using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // System.Threading.Volatile.Read(ref T) / Write(ref T, T) over a primitive T become the plain
    // ldind/stind of that width on the managed location.
    //
    // CoreLib implements them as `Unsafe.As<T, VolatileT>(ref location).Value` with the volatile.
    // prefix, and Unsafe.As's own IL body is a `throw new PlatformNotSupportedException()`
    // placeholder the JIT replaces; compiled as written, every volatile access threw. In this
    // single-threaded module no other thread can observe ordering, so a volatile access is exactly
    // an ordinary load or store of the same width and signedness.
    internal static class VolatileCalls
    {
        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records;
            if (records[slot] == MethodSpecCall && (records[slot + 3] & MethodSpecCallvirt) == 0)
            {
                VisitGeneric(scan, slot);
                return;
            }
            bool member = records[slot] == MemberCall && records[slot + 3] == 0x28;
            bool definition = records[slot] == Call && records[slot + 3] == 0;
            if (!member && !definition) return;
            int[] counts = scan.Counts();
            if (counts == null) { scan.Stop(); return; }
            int first = scan.First;
            int opcode = Access(image, layout, heaps, counts, first, records[slot + 1], member);
            if (opcode == 0) return;
            records[slot] = opcode <= 0x4f ? LoadIndirect : StoreIndirect;
            records[slot + 1] = opcode;
            records[slot + 3] = 0;
        }

        // #232 (lane G, Stage 883): the generic `T Read<T>(ref T) where T : class` and `void Write<T>(ref T, T) where T :
        // class`, as System.Text.Encodings.Web's UnicodeRanges.CreateRange publishes a lazily created range with
        // `Volatile.Write(ref range, UnicodeRange.Create(..))`. The class constraint makes T a reference, so the access is
        // exactly ldind.ref/stind.ref on the location (one thread, as above).
        private static void VisitGeneric(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records;
            int[] counts = scan.Counts();
            if (counts == null) { scan.Stop(); return; }
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec) < 0 ||
                spec[MethodSpecifications.Arity] != 1) return;
            int target = spec[MethodSpecifications.Target], row = target >> 1;
            uint name;
            int blob;
            if ((target & 1) != 0)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    reference[AssemblyReferences.Depth] != 0 ||
                    !IsVolatileType(image, heaps, layout, counts, reference[AssemblyReferences.ParentType])) return;
                name = (uint)reference[4];
                blob = reference[5];
            }
            else
            {
                if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts))
                    return;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, scan.First, owner,
                    "System.Threading", "Volatile")) return;
                name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            if (blob <= 0 || blob + 10 >= heaps[1]) return;
            int at = heaps[0] + blob;
            // T Read<T>(ref T):         [8] 10 01 01 1E 00 10 1E 00
            // void Write<T>(ref T, T):  [9] 10 01 02 01 10 1E 00 1E 00
            bool read = MatchesAscii(image, heaps, name, "Read");
            if (read && image[at] == 8 && image[at + 1] == 0x10 && image[at + 2] == 1 && image[at + 3] == 1 &&
                image[at + 4] == 0x1e && image[at + 5] == 0 && image[at + 6] == 0x10 && image[at + 7] == 0x1e && image[at + 8] == 0)
                records[slot] = LoadObjectIndirect;
            else if (!read && MatchesAscii(image, heaps, name, "Write") && image[at] == 9 && image[at + 1] == 0x10 &&
                image[at + 2] == 1 && image[at + 3] == 2 && image[at + 4] == 1 && image[at + 5] == 0x10 && image[at + 6] == 0x1e &&
                image[at + 7] == 0 && image[at + 8] == 0x1e && image[at + 9] == 0)
                records[slot] = StoreObjectIndirect;
            else return;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
        }

        // The ldind (Read) or stind (Write) opcode for a Volatile.Read/Write member over a
        // primitive, or 0.
        private static int Access(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row, bool member)
        {
            uint name;
            int blob;
            if (member)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    reference[AssemblyReferences.Depth] != 0 ||
                    !IsVolatileType(image, heaps, layout, counts, reference[AssemblyReferences.ParentType])) return 0;
                name = (uint)reference[4];
                blob = reference[5];
            }
            else
            {
                if (row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts))
                    return 0;
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                    "System.Threading", "Volatile")) return 0;
                name = (uint)MethodDefinitions.ReadColumn(image, layout, row, 3);
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            if (blob <= 0 || blob + 6 >= heaps[1]) return 0;
            int at = heaps[0] + blob;
            bool read = MatchesAscii(image, heaps, name, "Read");
            if (!read && !MatchesAscii(image, heaps, name, "Write")) return 0;
            // static T Read(ref T):           [5] 00 01 T 10 T
            // static void Write(ref T, T):    [6] 00 02 01 10 T T
            if (read)
            {
                if (image[at] != 5 || image[at + 1] != 0 || image[at + 2] != 1 || image[at + 4] != 0x10 ||
                    image[at + 3] != image[at + 5]) return 0;
                return LoadOpcode(image[at + 3]);
            }
            if (image[at] != 6 || image[at + 1] != 0 || image[at + 2] != 2 || image[at + 3] != 1 ||
                image[at + 4] != 0x10 || image[at + 5] != image[at + 6]) return 0;
            return StoreOpcode(image[at + 5]);
        }

        // System.Threading.Volatile through a platform facade: System.Runtime, netstandard, or the
        // System.Threading reference assembly an application compiles against.
        private static bool IsVolatileType(byte[] image, int[] heaps, int[] layout, int[] counts, int coded)
        {
            const string Space = "System.Threading";
            if (SpanMetadata.IsPlatformType(image, layout, heaps, coded, Space, "Volatile")) return true;
            if ((coded & 3) != 1) return false;
            var type = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadType(image, heaps, layout, coded >> 2, type) >= 0 &&
                type[AssemblyReferences.Depth] == 0 &&
                MatchesAscii(image, heaps, (uint)type[2], "Volatile") && MatchesAscii(image, heaps, (uint)type[3], Space) &&
                PlatformAssemblyIdentity.IsFrameworkAssembly(image, heaps, layout, counts,
                    type[AssemblyReferences.AssemblyRow], Space);
        }

        // ldind.* for a primitive element type (bool, char, (s)byte, (u)short, (u)int, (u)long,
        // float, double, nint, nuint), or 0.
        private static int LoadOpcode(int element) =>
            element == 2 || element == 5 ? 0x47 : element == 4 ? 0x46 : element == 6 ? 0x48 :
            element == 3 || element == 7 ? 0x49 : element == 8 ? 0x4a : element == 9 ? 0x4b :
            element == 0x0a || element == 0x0b ? 0x4c : element == 0x0c ? 0x4e : element == 0x0d ? 0x4f :
            element == 0x18 || element == 0x19 ? 0x4d : 0;

        private static int StoreOpcode(int element) =>
            element == 2 || element == 4 || element == 5 ? 0x52 : element == 3 || element == 6 || element == 7 ? 0x53 :
            element == 8 || element == 9 ? 0x54 : element == 0x0a || element == 0x0b ? 0x55 :
            element == 0x0c ? 0x56 : element == 0x0d ? 0x57 : element == 0x18 || element == 0x19 ? 0xdf : 0;
    }
}
