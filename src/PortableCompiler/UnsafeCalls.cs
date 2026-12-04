using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0104: System.Runtime.CompilerServices.Unsafe calls over primitive type arguments.
    //
    // - SkipInit<T>(out T): the CLR leaves the target's bits unspecified; Wasm locals and cells
    //   already hold a valid value. On `ldloca x` both records become nops; any other address
    //   (such as an out parameter) is popped.
    // - BitCast<TFrom, TTo>(TFrom) for primitives of equal size: the bits are reinterpreted.
    //   Integer stack values are normalized to the target (a byte or Boolean target keeps the low
    //   8 bits, sbyte and short sign-extend, char and ushort keep 16 bits); float and integer pairs
    //   use the Wasm reinterpret instructions.
    internal static class UnsafeCalls
    {
        // `static ref T AsRef<T>(ref readonly T)` declared by CoreLib's System.Runtime.CompilerServices.Unsafe.
        private static bool IsCoreAsReference(byte[] image, int[] layout, int[] heaps, int[] counts, int row)
        {
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.CompilerServices",
                    "Unsafe", "AsRef", new byte[] { 0x10, 1, 1, 0x10, 0x1e, 0, 0x10, 0x1e, 0 }, true);
        }

        // CoreLib's Unsafe.As<char, byte>(ref char) whose result feeds ReadUnaligned<uint>(ref byte) directly, with
        // nothing entering between them: the pair reads two UTF-16 units from the character location (#232 G1b).
        internal static bool IsCharacterPairCast(byte[] image, int[] layout, int[] heaps, int[] counts, int[] spec,
            int[] records, int slot, int[] clauses, int[] methodArguments)
        {
            int target = spec[MethodSpecifications.Target], at = spec[MethodSpecifications.Arguments];
            if (spec[MethodSpecifications.Arity] != 2 || (target & 1) != 0 || spec[MethodSpecifications.End] - at != 2 ||
                image[at] != 0x03 || image[at + 1] != 0x05 || !IsCoreAsLocation(image, layout, heaps, counts, target >> 1))
                return false;
            int next = RecordWalk.Forward(records, slot, clauses);
            if (next < 0 || records[next] != MethodSpecCall || records[next + 3] != 0) return false;
            var read = new int[MethodSpecifications.Width];
            return MethodSpecifications.Read(image, heaps, layout, counts, records[next + 1], read) >= 0 &&
                StaticByteIntrinsics.Identify(image, layout, heaps, counts, read, methodArguments) == StaticByteIntrinsics.ReadUInt32;
        }

        // The ldind (ReadUnaligned<T>(void*)) or stind (WriteUnaligned<T>(void*, T)) opcode for CoreLib's Unsafe over a
        // primitive T, or 0.
        private static int UnalignedPointerAccess(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row,
            int[] spec)
        {
            int at = spec[MethodSpecifications.Arguments];
            if (spec[MethodSpecifications.Arity] != 1 || spec[MethodSpecifications.End] - at != 1 || first < 0 ||
                !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return 0;
            bool read = CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.CompilerServices",
                "Unsafe", "ReadUnaligned", new byte[] { 0x10, 1, 1, 0x1e, 0, 0x0f, 0x01 }, true);
            if (!read && !CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.CompilerServices",
                "Unsafe", "WriteUnaligned", new byte[] { 0x10, 1, 2, 0x01, 0x0f, 0x01, 0x1e, 0 }, true)) return 0;
            switch (image[at])
            {
                case 0x02: case 0x05: return read ? 0x47 : 0x52; // bool, byte
                case 0x04: return read ? 0x46 : 0x52;            // sbyte
                case 0x03: case 0x07: return read ? 0x49 : 0x53; // char, ushort
                case 0x06: return read ? 0x48 : 0x53;            // short
                case 0x08: return read ? 0x4a : 0x54;            // int
                case 0x09: return read ? 0x4b : 0x54;            // uint
                case 0x0a: case 0x0b: return read ? 0x4c : 0x55; // long, ulong
                case 0x0c: return read ? 0x4e : 0x56;            // float
                case 0x0d: return read ? 0x4f : 0x57;            // double
                case 0x18: case 0x19: return read ? 0x4d : 0xdf; // nint, nuint
                default: return 0;
            }
        }

        // `static ref TTo As<TFrom, TTo>(ref TFrom)` declared by CoreLib's Unsafe.
        internal static bool IsCoreAsLocation(byte[] image, int[] layout, int[] heaps, int[] counts, int row)
        {
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.CompilerServices",
                    "Unsafe", "As", new byte[] { 0x10, 2, 1, 0x10, 0x1e, 1, 0x10, 0x1e, 0 }, true);
        }

        // Two primitive type arguments whose byrefs are one managed location: equal, int/uint or long/ulong.
        private static bool SameLocation(byte[] image, int[] spec)
        {
            int at = spec[MethodSpecifications.Arguments];
            if (at + 2 != spec[MethodSpecifications.End]) return false;
            int from = image[at], to = image[at + 1];
            return from == to && from >= 2 && from <= 0x0d || (from == 8 || from == 9) && (to == 8 || to == 9) ||
                (from == 0x0a || from == 0x0b) && (to == 0x0a || to == 0x0b);
        }

        // SameLocation after resolving generic type arguments in the caller's context. CoreLib's
        // SpanHelpers.Reverse<T>(ref T, nuint) dispatches on sizeof(T) through
        // `Unsafe.As<T, int>(ref buf)`: with T = int (or uint) both byrefs are one managed location,
        // so the call is a no-op. Unequal widths keep the placeholder call; they are unreachable
        // under the sizeof(T) guard, and a reachable one still throws rather than reinterpreting
        // a typed location.
        private static bool SameResolvedLocation(byte[] image, int[] layout, int[] heaps, int[] spec, Context context)
        {
            if (context == null) return false;
            var types = new int[2];
            if (MethodInstantiations.ReadArguments(context.Bundle, image, layout, heaps, context.Owner,
                context.Type, context.Objects, context.MethodArguments, spec, types) < 0) return false;
            int from = ScalarElement(types[0]), to = ScalarElement(types[1]);
            return from != 0 && to != 0 &&
                (from == to || (from == 8 || from == 9) && (to == 8 || to == 9) ||
                    (from == 0x0a || from == 0x0b) && (to == 0x0a || to == 0x0b));
        }

        // The primitive element type (bool through double) a resolved type key names, or 0.
        private static int ScalarElement(int type)
        {
            for (int element = 2; element <= 0x0d; element++)
                if (type == GenericScalar.Key(element)) return element;
            return 0;
        }

        // Lowers a call of CoreLib's own generic Unsafe.Add<T>(ref T, int/nint/nuint),
        // Subtract<T>(ref T, int/nint/nuint), IsAddressLessThan<T> or IsAddressGreaterThan<T>(ref T, ref T)
        // when T resolves, in the caller's context, to an element type with a lowered location (int,
        // uint, long, ulong). Their IL bodies throw PlatformNotSupportedException for the JIT to
        // replace, so a call left as written throws where the CLR computes an address.
        private static bool CoreLocationCall(byte[] image, int[] layout, int[] heaps, int[] counts, int row,
            int[] spec, Context context, int[] records, int slot)
        {
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            const string Space = "System.Runtime.CompilerServices";
            int kind = 0, flag = 0;
            for (int offset = 0; offset < 3 && kind == 0; offset++)
            {
                // static ref T Add/Subtract<T>(ref T, int32 | native int | native uint)
                var offsetSignature = new byte[] { 0x10, 1, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0,
                    (byte)(offset == 0 ? 0x08 : offset == 1 ? 0x18 : 0x19) };
                if (CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, Space, "Unsafe", "Add",
                    offsetSignature, true)) kind = OffsetLocation;
                else if (CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, Space, "Unsafe", "Subtract",
                    offsetSignature, true)) { kind = OffsetLocation; flag = 1; }
            }
            // static bool IsAddressLessThan/GreaterThan<T>(ref T, ref T)
            var compareSignature = new byte[] { 0x10, 1, 2, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0 };
            if (kind == 0 && CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, Space, "Unsafe",
                "IsAddressLessThan", compareSignature, true)) kind = LocationCompare;
            if (kind == 0 && CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, Space, "Unsafe",
                "IsAddressGreaterThan", compareSignature, true)) { kind = LocationCompare; flag = 1; }
            // static bool AreSame<T>(ref T, ref T): flag 2 (lane C3b, #232: SpanHelpers.SequenceEqual's fast path).
            if (kind == 0 && CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, Space, "Unsafe",
                "AreSame", compareSignature, true)) { kind = LocationCompare; flag = 2; }
            // static nint ByteOffset<T>(ref T origin, ref T target): flag 3 (#232 G1b: BitmapCharSearchValues.IndexOfAny).
            if (kind == 0 && CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, Space, "Unsafe",
                "ByteOffset", ByteOffsetSignature, true)) { kind = LocationCompare; flag = 3; }
            return kind != 0 && LowerLocationCall(image, layout, heaps, spec, context, records, slot, kind, flag);
        }

        // static nint ByteOffset<T>(ref T, ref T)
        internal static readonly byte[] ByteOffsetSignature = { 0x10, 1, 2, 0x18, 0x10, 0x1e, 0, 0x10, 0x1e, 0 };
        // static bool AreSame<T>(ref T, ref T)
        internal static readonly byte[] AreSameSignature = { 0x10, 1, 2, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0 };

        // static ref T Add<T>(ref T, int32 | native int | native uint)
        internal static byte[] AddSignature(byte offset) => new byte[] { 0x10, 1, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0, offset };

        // #232 (G1b): MethodSpec `row` closes System.Runtime.CompilerServices.Unsafe's `name`<char> with method signature
        // `signature`: CoreLib's own MethodDef, or another assembly's MemberRef into the Unsafe assembly (#616's form).
        internal static bool IsCharacterCall(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int row,
            string name, byte[] signature)
        {
            if (CoreStringRange.IsClosedMethod(image, layout, heaps, counts, first, 0x2b000000u | (uint)row,
                "System.Runtime.CompilerServices", "Unsafe", name, new byte[] { 3 }, signature)) return true;
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, row, spec) < 0) return false;
            int target = spec[MethodSpecifications.Target], at = spec[MethodSpecifications.Arguments];
            if ((target & 1) == 0 || spec[MethodSpecifications.Arity] != 1 || spec[MethodSpecifications.End] - at != 1 ||
                image[at] != 0x03) return false;
            var member = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) >= 0 &&
                member[AssemblyReferences.Depth] == 0 && MatchesAscii(image, heaps, (uint)member[2], "Unsafe") &&
                MatchesAscii(image, heaps, (uint)member[3], "System.Runtime.CompilerServices") &&
                PlatformAssemblyIdentity.IsUnsafeAssembly(image, heaps, layout, counts, member[AssemblyReferences.AssemblyRow]) &&
                MatchesAscii(image, heaps, (uint)member[4], name) && SignatureIs(image, heaps, member[5], signature);
        }

        // The rewrite CoreLocationCall and MemberLocationCall share: OffsetLocation (flag 1: Subtract) or
        // LocationCompare (flag 1: greater than) over T resolved in the caller's context, or false.
        private static bool LowerLocationCall(byte[] image, int[] layout, int[] heaps, int[] spec, Context context,
            int[] records, int slot, int kind, int flag)
        {
            var types = new int[1];
            if (MethodInstantiations.ReadArguments(context.Bundle, image, layout, heaps, context.Owner,
                context.Type, context.Objects, context.MethodArguments, spec, types) < 0) return false;
            // Lane C3b (#232): AreSame<T> over any managed location of T with the (owner, index) carrier, such as
            // SpanHelpers.SequenceEqual(ref byte, ref byte, nuint)'s `if (Unsafe.AreSame(ref first, ref second))`. Two
            // locations name the same storage exactly when both are null, or both have the same owner and index.
            // The operand is T's location type; value locations (a different carrier) keep the placeholder's trap.
            if (kind == LocationCompare && flag >= 2)
            {
                int location = ManagedReferenceSignatures.ElementLocation(context.Objects, types[0]);
                if (!SignatureTypes.IsManagedLocation(location)) return false;
                // ByteOffset only over 16-bit elements, whose locations always pair a Chars owner with an element index
                // (or a null owner with a byte address); other carriers may index fields (UnsafeLocationWasm.ByteOffset).
                if (flag == 3 && !SignatureTypes.IsPacked16ReadLocation(location)) return false;
                records[slot] = kind;
                records[slot + 1] = location;
                records[slot + 3] = flag;
                return true;
            }
            int element = ScalarElement(types[0]);
            // #232: ushort and short elements share char's packed 16-bit cells (CharacterLocation and Int16Location),
            // as String.Replace's and IndexOf(char)'s value-type searches move over them.
            if ((element == 0x03 || element == 0x06 || element == 0x07) && kind == OffsetLocation)
            {
                // Character locations keep their own bounds-checked element offset (decision 0145).
                records[slot] = OffsetCharacterLocation;
                records[slot + 1] = 0;
                records[slot + 3] = flag == 1 ? StaticByteIntrinsics.CharacterElementBack
                    : StaticByteIntrinsics.CharacterElementOffset;
                return true;
            }
            int vector = element == 0x03 || element == 0x07 ? Chars : ElementVector(element);
            if (vector == 0) return false;
            records[slot] = kind;
            records[slot + 1] = vector;
            records[slot + 3] = flag;
            return true;
        }

        // The caller's generic context, to resolve CoreLib's own `GetArrayDataReference<T>` over T.
        internal sealed class Context
        {
            internal readonly BundleImages Bundle;
            internal readonly int Owner, Type;
            internal readonly int[] MethodArguments, Objects;

            internal Context(BundleImages bundle, int owner, int type, int[] methodArguments, int[] objects)
            {
                Bundle = bundle;
                Owner = owner;
                Type = type;
                MethodArguments = methodArguments;
                Objects = objects;
            }
        }

        // `static ref T GetArrayDataReference<T>(T[])` declared by CoreLib's MemoryMarshal.
        internal static bool IsCoreArrayDataReference(byte[] image, int[] layout, int[] heaps, int[] counts, int row)
        {
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.InteropServices",
                    "MemoryMarshal", "GetArrayDataReference", new byte[] { 0x10, 1, 1, 0x10, 0x1e, 0, 0x1d, 0x1e, 0 }, true);
        }

        // The element vector of a resolved type argument that has a lowered element location.
        private static int ResolvedDataVector(int type) =>
            type == GenericScalar.Key(0x08) || type == GenericScalar.Key(0x09) ? Ints :
            type == GenericScalar.Key(0x0a) || type == GenericScalar.Key(0x0b) ? Longs :
            type == GenericScalar.Key(0x03) ? Chars : 0;

        // CoreLibCallLowering rule: the match and rewrite at one slot.
        internal static void Visit(CoreLibCallScan scan, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records, clauses = scan.Clauses;
            Context context = scan.UnsafeContext;
            // Bit 0 of a MethodSpecCall's flags marks a branch target. Only IsBitwiseEquatable<T>, a call without
            // arguments that becomes a constant in the same slot, is lowered there (Array.IndexOf<T> branches to it
            // past its range checks, Stage 795); every other rewrite here keeps requiring an unmarked call.
            if (records[slot] != MethodSpecCall || (records[slot + 3] & ~1) != 0) return;
            bool branchTarget = records[slot + 3] != 0;
            int[] counts = scan.Counts();
            if (counts == null) { scan.Stop(); return; }
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, records[slot + 1], spec) < 0) return;
            int target = spec[MethodSpecifications.Target];
            if (branchTarget)
            {
                if ((target & 1) == 0 && context != null && spec[MethodSpecifications.Arity] == 1 &&
                    IsCoreBitwiseEquatable(image, layout, heaps, counts, target >> 1))
                    FoldBitwiseEquatable(scan, counts, spec, slot);
                return;
            }
            // #232 (G1b): CoreLib's own ReadUnaligned<T>(void*) / WriteUnaligned<T>(void*, T) over a primitive T, as
            // the UTF-8 transcoder reads and writes its native buffers. Their IL bodies are throw placeholders the JIT
            // replaces with an unaligned load or store of T, which is the plain ldind/stind of T's width on wasm32
            // linear memory (Wasm loads and stores have no alignment requirement).
            int unaligned = (target & 1) == 0 ? UnalignedPointerAccess(image, layout, heaps, counts, scan.First, target >> 1, spec) : 0;
            if (unaligned != 0)
            {
                records[slot] = unaligned < 0x50 ? LoadIndirect : StoreIndirect;
                records[slot + 1] = unaligned;
                records[slot + 3] = 0;
                return;
            }
            if ((target & 1) == 0 && spec[MethodSpecifications.Arity] == 2 &&
                IsCoreAsLocation(image, layout, heaps, counts, target >> 1) &&
                OverlayRead(image, layout, heaps, spec, context, records, slot, clauses))
                return;
            if ((target & 1) == 0)
            {
                // CoreLib's own Unsafe.AsRef<T>(ref readonly T) (Interlocked.Read) and
                // Unsafe.As<TFrom, TTo>(ref TFrom) between integers that share one managed location
                // (Interlocked.Decrement(ref uint) -> ref int): their IL bodies are
                // `throw new PlatformNotSupportedException()` placeholders the JIT replaces. The
                // managed location passes through unchanged, so the call is a no-op.
                if (spec[MethodSpecifications.Arity] == 1 && IsCoreAsReference(image, layout, heaps, counts, target >> 1) ||
                    spec[MethodSpecifications.Arity] == 2 &&
                    (SameLocation(image, spec) || SameResolvedLocation(image, layout, heaps, spec, context)) &&
                    IsCoreAsLocation(image, layout, heaps, counts, target >> 1))
                {
                    records[slot] = Nop;
                    records[slot + 1] = 0;
                }
                // CoreLib's own Unsafe.Add/Subtract/IsAddressLessThan/IsAddressGreaterThan<T> over an
                // int or long element T (SpanHelpers.ReverseInner<T>): placeholder bodies like As.
                else if (context != null && spec[MethodSpecifications.Arity] == 1 &&
                    CoreLocationCall(image, layout, heaps, counts, target >> 1, spec, context, records, slot))
                    return;
                // #232: RuntimeHelpers.IsBitwiseEquatable<T>() is a JIT intrinsic whose IL body throws
                // InvalidOperationException, so every MemoryExtensions search over a non-char T (Contains<bool> in
                // SearchValues.TryGetSingleRange) escaped with that exception where the CLR returns.
                else if (context != null && spec[MethodSpecifications.Arity] == 1 &&
                    IsCoreBitwiseEquatable(image, layout, heaps, counts, target >> 1))
                    FoldBitwiseEquatable(scan, counts, spec, slot);
                // CoreLib's own MemoryMarshal.GetArrayDataReference<T>(T[]) (Array.IndexOf<T>, ArrayPool,
                // SpanHelpers): its IL calls itself, so it is lowered here like the MemberRef form, with
                // T resolved in the caller's generic context. Other element types keep lane G's -2.
                else if (context != null && spec[MethodSpecifications.Arity] == 1 &&
                    IsCoreArrayDataReference(image, layout, heaps, counts, target >> 1))
                {
                    var types = new int[1];
                    if (MethodInstantiations.ReadArguments(context.Bundle, image, layout, heaps, context.Owner,
                        context.Type, context.Objects, context.MethodArguments, spec, types) >= 0)
                    {
                        int vector = ResolvedDataVector(types[0]);
                        if (vector != 0)
                        {
                            records[slot] = ArrayDataReference;
                            records[slot + 1] = vector;
                            records[slot + 3] = 0;
                        }
                    }
                }
                return;
            }
            // Otherwise a MemberRef into the platform Unsafe class.
            var member = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) < 0 ||
                member[AssemblyReferences.Depth] != 0) return;
            int single = spec[MethodSpecifications.Arity] == 1 &&
                spec[MethodSpecifications.Arguments] + 1 == spec[MethodSpecifications.End]
                ? image[spec[MethodSpecifications.Arguments]] : 0;
            // MemoryMarshal.GetArrayDataReference<T>(T[]): the location of element 0, null-checked
            // but not bounds-checked, as the CLR returns it even for an empty array. CoreLib's IL
            // for it calls itself (a JIT intrinsic), so an unlowered call never returns.
            // Decision 0145: char[] gives a character location (an ArrayPool buffer for a P/Invoke).
            int dataVector = single == 0x03 ? Chars : ElementVector(single);
            if (dataVector != 0 && MatchesAscii(image, heaps, (uint)member[4], "GetArrayDataReference") &&
                MatchesAscii(image, heaps, (uint)member[2], "MemoryMarshal") &&
                MatchesAscii(image, heaps, (uint)member[3], "System.Runtime.InteropServices") &&
                PlatformAssemblyIdentity.IsPlatformAssembly(image, heaps, layout, counts, member[AssemblyReferences.AssemblyRow]))
            {
                records[slot] = ArrayDataReference;
                records[slot + 1] = dataVector;
                records[slot + 3] = 0;
                return;
            }
            if (!MatchesAscii(image, heaps, (uint)member[2], "Unsafe") ||
                !MatchesAscii(image, heaps, (uint)member[3], "System.Runtime.CompilerServices") ||
                !PlatformAssemblyIdentity.IsUnsafeAssembly(image, heaps, layout, counts, member[AssemblyReferences.AssemblyRow]))
                return;
            uint name = (uint)member[4];
            int arity = spec[MethodSpecifications.Arity], arguments = spec[MethodSpecifications.Arguments];
            // #616: the same lowerings as CoreLib's own calls, for any assembly's MemberRef (WinForms,
            // System.Private.Windows.Core, System.Drawing.Common). Their bodies are PlatformNotSupportedException
            // placeholders the JIT replaces, so a call left as written throws where the CLR computes an address.
            // AsRef<T>(ref readonly T) and As<TFrom, TTo>(ref TFrom) between one managed location pass it through.
            if (arity == 1 && MatchesAscii(image, heaps, name, "AsRef") &&
                SignatureIs(image, heaps, member[5], new byte[] { 0x10, 1, 1, 0x10, 0x1e, 0, 0x10, 0x1e, 0 }) ||
                arity == 2 && MatchesAscii(image, heaps, name, "As") &&
                SignatureIs(image, heaps, member[5], new byte[] { 0x10, 2, 1, 0x10, 0x1e, 1, 0x10, 0x1e, 0 }) &&
                (SameLocation(image, spec) || SameResolvedLocation(image, layout, heaps, spec, context)))
            {
                records[slot] = Nop;
                records[slot + 1] = 0;
                return;
            }
            if (arity == 2 && MatchesAscii(image, heaps, name, "As") &&
                SignatureIs(image, heaps, member[5], new byte[] { 0x10, 2, 1, 0x10, 0x1e, 1, 0x10, 0x1e, 0 }) &&
                OverlayRead(image, layout, heaps, spec, context, records, slot, clauses))
                return;
            // #616: Add/Subtract<T>(ref T, int | nint | nuint) and IsAddressLessThan/GreaterThan<T> with T resolved in the
            // caller's context, as CoreLocationCall lowers CoreLib's own calls.
            if (arity == 1 && context != null && MemberLocationCall(image, layout, heaps, member, spec, context, records, slot))
                return;
            if (arity == 1 && MatchesAscii(image, heaps, name, "SkipInit"))
            {
                int address = Producer(records, slot, clauses);
                if (address >= 0 && records[address] == FrameAddress)
                {
                    records[address] = Nop;
                    records[slot] = Nop;
                }
                // #232 (G1b): `ldarg.0; ldflda F; call SkipInit<T>` in a constructor of System.Value
                // (Unsafe.SkipInit(out _union)): the field of `this` keeps its contents, and computing the
                // address of a field of argument 0 has no effect, so all three records are no-ops.
                // Only on a value type's own field: its `this` is a managed address, never null, so no
                // NullReferenceException is lost.
                else if (address >= 0 && records[address] == FieldAddress && records[address + 3] == 0 && context != null &&
                    IsThisLoad(records, Producer(records, address, clauses)) &&
                    IsValueField(image, layout, heaps, records[address + 1], context))
                {
                    records[Producer(records, address, clauses)] = Nop;
                    records[address] = Nop;
                    records[slot] = Nop;
                }
                else records[slot] = Pop; // an existing managed address (an out parameter): [address] -> []
                return;
            }
            // Unsafe.Add<T>(ref T, int or nint): the location `offset` elements further on. A read or
            // write outside the array traps, where the CLR's behavior is undefined.
            if (arity == 1 && ElementVector(single) != 0 && MatchesAscii(image, heaps, name, "Add") &&
                AddsToReference(image, heaps, member[5]))
            {
                records[slot] = OffsetLocation;
                records[slot + 1] = ElementVector(single);
                records[slot + 3] = 0;
                return;
            }
            if (arity != 2 || !MatchesAscii(image, heaps, name, "BitCast") ||
                arguments + 2 != spec[MethodSpecifications.End]) return;
            int from = image[arguments], to = image[arguments + 1];
            if (Size(from) == 0 || Size(from) != Size(to)) return;
            records[slot] = PrimitiveBitCast;
            records[slot + 1] = from;
            records[slot + 3] = to;
        }

        // A CoreLib IsBitwiseEquatable<T>() call over a T resolved in the caller's context becomes the JIT's constant.
        // False when the call is something else or T doesn't resolve (the call then keeps its located -2 body).
        // As decision 0104's feature queries: a brtrue/brfalse that consumes the constant directly becomes a nop or an
        // unconditional branch, and Finish removes the code no longer reachable (Array.IndexOf<string>'s
        // GetArrayDataReference<string> path, which has no representation here and which the CLR never runs).
        private static bool FoldBitwiseEquatable(CoreLibCallScan scan, int[] counts, int[] spec, int slot)
        {
            byte[] image = scan.Image;
            int[] layout = scan.Layout, heaps = scan.Heaps, records = scan.Records;
            Context context = scan.UnsafeContext;
            int target = spec[MethodSpecifications.Target];
            if (context == null || (target & 1) != 0 || spec[MethodSpecifications.Arity] != 1 ||
                !IsCoreBitwiseEquatable(image, layout, heaps, counts, target >> 1)) return false;
            var types = new int[1];
            if (MethodInstantiations.ReadArguments(context.Bundle, image, layout, heaps, context.Owner,
                context.Type, context.Objects, context.MethodArguments, spec, types) < 0) return false;
            int value = BitwiseEquatable(types[0], context.Objects) ? 1 : 0;
            records[slot] = Constant;
            records[slot + 1] = value;
            records[slot + 3] = 0;
            int branch = records[slot + 2] * Width;
            if (branch >= records.Length || records[branch] != Conditional ||
                ValueOperands.Entry(records, branch / Width, scan.Clauses)) return true;
            int comparison = records[branch + 3];
            if (comparison != 0 && comparison != 0x45) return true; // brtrue / brfalse only
            // The constant stays a Nop record (it may be a branch target). brtrue jumps when the value is 1,
            // brfalse (0x45) when it is 0.
            records[slot] = Nop;
            records[slot + 1] = 0;
            records[branch] = (comparison == 0x45) == (value == 0) ? Branch : Nop;
            records[branch + 3] = 0;
            scan.BitwiseBranchFolded = true;
            return true;
        }

        // CoreLibCallLowering rule: after the scan. Methods with exception clauses keep their dead code, as in
        // IsaFolding.Finish; only the constant and the branch are folded there.
        internal static void Finish(CoreLibCallScan scan)
        {
            if (scan.BitwiseBranchFolded && scan.Clauses.Length == 0) RuntimeTypeBranches.RemoveUnreachable(scan.Records);
        }

        // #232 (swarm G1): `Unsafe.As<TFrom, TTo>(ref TFrom)` whose result `ldobj TTo` reads at once, where TFrom is an
        // explicit-layout value with slots (decision 0137) and TTo a sequential value of integer fields. GuidResult.ToGuid
        // does `ldarg.0; Unsafe.AsRef(in this); Unsafe.As<GuidResult, Guid>; ldobj Guid`. An explicit value's methods take
        // their receiver by value (decision 0049), so the pair becomes one OverlayValue that builds TTo from TFrom's
        // bytes, and the ldobj becomes a Nop. StackDepths requires the TFrom value itself on the stack, so an address (a
        // local's or a field's) stays a located -2.
        //
        // The result is exact only where every TTo byte is a byte TFrom's represented fields store. Each TTo field must
        // be an integer whose native width is its storage width (no bool, char or float), at the offset natural
        // alignment gives. That offset is checked against the native layout, so Pack and explicit sizes are refused.
        // Its bytes must lie inside one TFrom slot (a merged i64 slot or a single integer field) and be covered by TFrom
        // fields. GuidResult's `_e` is byte 9, inside the slot shared by `_defg`, `_de`, `_d` and `_fg`. Each TTo
        // field's (slot, byte shift) is kept in the unused records after the call and the ldobj, kind still zero, as
        // switch tables keep their targets.
        private static bool OverlayRead(byte[] image, int[] layout, int[] heaps, int[] spec, Context context,
            int[] records, int slot, int[] clauses)
        {
            if (context == null) return false;
            var types = new int[2];
            if (MethodInstantiations.ReadArguments(context.Bundle, image, layout, heaps, context.Owner,
                context.Type, context.Objects, context.MethodArguments, spec, types) < 0) return false;
            int from = types[0], to = types[1];
            int[] objects = context.Objects;
            if (from == to || !ObjectLayouts.HasExplicitSlots(objects, from) || !ObjectLayouts.IsValueType(objects, to) ||
                ObjectLayouts.IsExplicitValue(objects, to)) return false;
            int load = RecordWalk.Forward(records, slot, clauses);
            if (load < 0 || records[load] != LoadObject || load != records[slot + 2] * Width) return false;
            int token = records[load + 1];
            if ((token >> 24) != 0x02 && (token >> 24) != 0x01) return false;
            // TypeDefOrRef coded index: TypeDef tag 0, TypeRef tag 1.
            int coded = (token & 0xffffff) << 2 | ((token >> 24) == 0x01 ? 1 : 0);
            if (BundleLayouts.RegisterType(context.Bundle, image, layout, heaps, context.Owner, coded, objects, true, true) != to)
                return false;
            var encoded = new int[64];
            int count = OverlayFields(context.Bundle, objects, from, to, encoded);
            if (count <= 0) return false;
            int words = (count + 2) / 3;
            for (int word = 0; word < words; word++)
                if (OverlaySpare(records, slot, word) < 0) return false;
            for (int word = 0; word < words; word++)
            {
                int packed = 0;
                for (int i = 0; i < 3 && word * 3 + i < count; i++) packed |= encoded[word * 3 + i] << (9 * i);
                records[OverlaySpare(records, slot, word) + 1] = packed;
            }
            records[slot] = OverlayValue;
            records[slot + 1] = to;
            records[slot + 3] = from;
            records[load] = Nop;
            records[load + 1] = 0;
            records[load + 3] = 0;
            return true;
        }

        // The record of the `word`-th unused IL offset (kind 0) inside the call or the ldobj that follows it, or -1.
        internal static int OverlaySpare(int[] records, int slot, int word)
        {
            int load = records[slot + 2];
            for (int pc = slot / Width + 1, seen = 0; pc < load + 5 && pc * Width < records.Length; pc++)
            {
                if (pc == load || records[pc * Width] != 0) continue;
                if (seen++ == word) return pc * Width;
            }
            return -1;
        }

        // The TTo field at `ordinal` (in struct.new order) is TFrom slot (code >> 3)'s bytes from (code & 7):
        // each code is 9 bits, three to a spare word.
        internal static int OverlayCode(int[] records, int slot, int ordinal) =>
            (records[OverlaySpare(records, slot, ordinal / 3) + 1] >> (9 * (ordinal % 3))) & 0x1ff;

        // Fills `encoded` with one (slot << 3 | shift) per stored TTo field and returns their count, or -1.
        private static int OverlayFields(BundleImages bundle, int[] objects, int from, int to, int[] encoded)
        {
            byte[] source = bundle.Get(ObjectLayouts.AssemblyOf(objects, from));
            var sourceLayout = new int[4];
            var sourceHeaps = new int[8];
            if (source == null || CompressedTables.FindWithHeaps(source, sourceLayout, sourceHeaps) < 0) return -1;
            int sourceFields = ObjectLayouts.FieldCount(objects, from), sourceFirst = ObjectLayouts.FirstRow(objects, from);
            var offsets = new int[sourceFields];
            if (ExplicitValueLayouts.Read(source, sourceHeaps, sourceLayout, ObjectLayouts.TypeDef(objects, from), sourceFirst,
                offsets, wide: true) < 0) return -1;
            int slots = ObjectLayouts.LayoutFieldCount(objects, from);
            if (slots > 64) return -1;
            var begins = new int[slots];
            var ends = new int[slots]; // the end of the bytes a slot's members store (a merged slot may hold fewer than 8)
            for (int i = 0; i < slots; i++) begins[i] = -1;
            long covered = 0; // TFrom bytes 0..63 a represented field stores
            for (int index = 0; index < sourceFields; index++)
            {
                int storage = ObjectLayouts.FieldTypeAt(objects, from, index);
                int projection = storage == 0 ? -1 : ObjectLayouts.FieldOrdinal(objects, from, sourceFirst + index);
                if (projection < 0 || offsets[index] <= 0) continue;
                int offset = offsets[index] - 1, width = ExplicitValueLayouts.Width(storage);
                int rawSlot = projection / ObjectLayouts.ExplicitSlotWidth;
                if (rawSlot >= slots) return -1;
                begins[rawSlot] = offset - projection % ObjectLayouts.ExplicitSlotWidth;
                if (width == 0 || offset + width > 64) continue;
                if (offset + width > ends[rawSlot]) ends[rawSlot] = offset + width;
                for (int at = offset; at < offset + width; at++) covered |= 1L << at;
            }

            int owner = ObjectLayouts.AssemblyOf(objects, to), definition = ObjectLayouts.TypeDef(objects, to);
            int first = ObjectLayouts.FirstRow(objects, to), fields = ObjectLayouts.FieldCount(objects, to);
            var field = new int[2];
            int natural = 0, count = 0;
            for (int index = 0; index < fields; index++)
            {
                int storage = ObjectLayouts.FieldTypeAt(objects, to, index);
                if (storage == 0) continue;
                int width = ExplicitValueLayouts.Width(storage);
                if (width == 0 || storage == F32 || storage == F64 ||
                    NativeValueLayouts.Field(bundle, owner, definition, first + index, field) < 0 ||
                    LoadWidth(field[1]) != width) return -1;
                natural = (natural + width - 1) / width * width;
                if (field[0] != natural || natural + width > 64 || count >= encoded.Length) return -1;
                for (int at = natural; at < natural + width; at++)
                    if ((covered & (1L << at)) == 0) return -1;
                int found = -1;
                for (int rawSlot = 0; rawSlot < slots && found < 0; rawSlot++)
                {
                    int physical = ObjectLayouts.LayoutFieldType(objects, from, rawSlot);
                    int extent = physical == I64 ? ObjectLayouts.ExplicitSlotWidth : IntegerSlotWidth(physical);
                    if (extent != 0 && begins[rawSlot] >= 0 && begins[rawSlot] <= natural &&
                        natural + width <= begins[rawSlot] + extent && natural + width <= ends[rawSlot]) found = rawSlot;
                }
                if (found < 0) return -1;
                encoded[count++] = found << 3 | (natural - begins[found]);
                natural += width;
            }
            return count;
        }

        // The byte width of a slot holding one integer field (read as i32), or 0.
        private static int IntegerSlotWidth(int physical) =>
            physical == F32 || physical == F64 || physical == I64 ? 0 : ExplicitValueLayouts.Width(physical) == 8 ? 0 :
            ExplicitValueLayouts.Width(physical);

        // The byte width an ldind opcode reads; 0 for native ints, floats and references.
        private static int LoadWidth(int opcode)
        {
            switch (opcode)
            {
                case 0x46: case 0x47: return 1;
                case 0x48: case 0x49: return 2;
                case 0x4a: case 0x4b: return 4;
                case 0x4c: return 8;
                default: return 0;
            }
        }

        // `static bool IsBitwiseEquatable<T>()` declared by CoreLib's RuntimeHelpers.
        // `call bool RuntimeHelpers::IsBitwiseEquatable<T>()` becomes the JIT's constant for the resolved T.
        private static bool IsCoreBitwiseEquatable(byte[] image, int[] layout, int[] heaps, int[] counts, int row)
        {
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
            return first >= 0 && PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) &&
                CoreStringRange.IsMethod(image, layout, heaps, counts, first, row, "System.Runtime.CompilerServices",
                    "RuntimeHelpers", "IsBitwiseEquatable", new byte[] { 0x10, 1, 0, 2 }, true);
        }

        // The JIT's answer for a resolved T: true for bool, char, the integers, nint/nuint and enums (bitwise equality is
        // their Equals); false for references, float and double (NaN and -0.0). Other structs answer false: the CLR may say
        // true for some, but the flag only chooses between a bitwise fast path and the Equals path, which give the same
        // results, so false never changes what a search returns.
        private static bool BitwiseEquatable(int type, int[] objects)
        {
            int element = ScalarElement(type);
            if (element >= 2 && element <= 0x0b) return true;
            if (type == GenericScalar.Key(0x18) || type == GenericScalar.Key(0x19)) return true;
            return ObjectLayouts.IsEnumKey(type);
        }

        // #616: CoreLib's System.Runtime.CompilerServices.Unsafe method `row` whose IL body is the placeholder the JIT
        // replaces: `newobj PlatformNotSupportedException::.ctor(); throw`, optionally after naming its type argument
        // (AsPointer, As, AreSame, Copy, ByteOffset, ReadUnaligned, Add over T,
        // AsRef(void*), Unbox, IsAddressLessThan, ...). A call that every lowering left as written would link to it and
        // throw where the CLR computes an address, so the caller reports a located -2 at the call instead.
        internal static bool IsPlaceholder(byte[] image, int[] layout, int[] heaps, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || row < 1 || row > counts[6] || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts))
                return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                "System.Runtime.CompilerServices", "Unsafe")) return false;
            var body = new int[6];
            if (MethodBodies.Read(image, (uint)MethodDefinitions.ReadColumn(image, layout, row, 0), body) != 0) return false;
            int at = body[0];
            // The second placeholder form (ReadUnaligned, WriteUnaligned, Add, Subtract, AddByteOffset over T) first names
            // its type argument: `ldtoken !!0; call Type.GetTypeFromHandle; callvirt Object.ToString; pop`, 16 bytes.
            // Here that ToString would throw InvalidOperationException before the placeholder's own exception, so a
            // MemoryExtensions.Contains<bool> on its BitCast path escaped as that exception instead of a trap.
            if (body[1] == 22 && image[at] == 0xd0 && image[at + 5] == 0x28 && image[at + 10] == 0x6f && image[at + 15] == 0x26)
                at += 16;
            else if (body[1] != 6) return false;
            if (image[at] != 0x73 || image[at + 5] != 0x7a) return false;
            uint token = U32(image, (uint)(at + 1));
            if (token >> 24 != 6) return false;
            int constructorOwner = ObjectLayouts.Owner(image, heaps, layout, (int)(token & 0xffffff), false);
            return constructorOwner >= 1 && ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first,
                constructorOwner, "System", "PlatformNotSupportedException");
        }

        // #616: a MemberRef's method signature blob equals `expected`.
        private static bool SignatureIs(byte[] image, int[] heaps, int blob, byte[] expected)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size != expected.Length || size > limit - next[0]) return false;
            for (int i = 0; i < size; i++)
                if (image[next[0] + i] != expected[i]) return false;
            return true;
        }

        // #616: the MemberRef form of CoreLocationCall's Add, Subtract, IsAddressLessThan and IsAddressGreaterThan.
        private static bool MemberLocationCall(byte[] image, int[] layout, int[] heaps, int[] member, int[] spec,
            Context context, int[] records, int slot)
        {
            uint name = (uint)member[4];
            int kind = 0, flag = 0;
            bool add = MatchesAscii(image, heaps, name, "Add"), subtract = MatchesAscii(image, heaps, name, "Subtract");
            for (int offset = 0; offset < 3 && kind == 0 && (add || subtract); offset++)
                if (SignatureIs(image, heaps, member[5], new byte[] { 0x10, 1, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0,
                    (byte)(offset == 0 ? 0x08 : offset == 1 ? 0x18 : 0x19) }))
                {
                    kind = OffsetLocation;
                    flag = subtract ? 1 : 0;
                }
            var compareSignature = new byte[] { 0x10, 1, 2, 2, 0x10, 0x1e, 0, 0x10, 0x1e, 0 };
            if (kind == 0 && SignatureIs(image, heaps, member[5], compareSignature))
            {
                if (MatchesAscii(image, heaps, name, "IsAddressLessThan")) kind = LocationCompare;
                else if (MatchesAscii(image, heaps, name, "IsAddressGreaterThan")) { kind = LocationCompare; flag = 1; }
                else if (MatchesAscii(image, heaps, name, "AreSame")) { kind = LocationCompare; flag = 2; }
            }
            if (kind == 0 && MatchesAscii(image, heaps, name, "ByteOffset") && SignatureIs(image, heaps, member[5], ByteOffsetSignature))
            {
                kind = LocationCompare;
                flag = 3;
            }
            return kind != 0 && LowerLocationCall(image, layout, heaps, spec, context, records, slot, kind, flag);
        }

        // The record whose only successor is `slot`, when `slot` is not a branch target.
        private static bool IsThisLoad(int[] records, int slot) => slot >= 0 && records[slot] == Load && records[slot + 1] == 0;

        // Whether FieldDef `field` belongs to a registered value type of this assembly.
        private static bool IsValueField(byte[] image, int[] layout, int[] heaps, int field, Context context)
        {
            int declaring = ObjectLayouts.Owner(image, heaps, layout, field, true);
            if (declaring < 1) return false;
            int type = ObjectLayouts.Find(context.Objects, context.Owner, declaring, new int[0]);
            return type > 0 && ObjectLayouts.IsValueType(context.Objects, type);
        }

        private static int Producer(int[] records, int slot, int[] clauses)
        {
            if (ValueOperands.Entry(records, slot / Width, clauses)) return -1;
            for (int at = 0; at < records.Length; at += Width)
                if (records[at] != 0 && records[at + 2] * Width == slot) return at;
            return -1;
        }

        // The Wasm vector of Int32/UInt32 and Int64/UInt64 elements, or 0. A `ref byte` local is a
        // read-only static byte location in this compiler, so byte elements stay diagnosed here.
        internal static int ElementVector(int element) =>
            element == 0x08 || element == 0x09 ? Ints : element == 0x0a || element == 0x0b ? Longs : 0;

        // The managed location type of a vector's elements.
        internal static int ElementLocation(int vector) =>
            vector == Ints ? Int32Location : vector == Chars ? CharacterLocation : Int64Location;

        // !!0& Add<T>(!!0&, int32 or native int)
        private static bool AddsToReference(byte[] image, int[] heaps, int blob)
        {
            if (blob < 1 || !Fits((uint)blob, 11, (uint)heaps[1])) return false;
            uint s = (uint)(heaps[0] + blob);
            return image[s] == 10 && image[s + 1] == 0x10 && image[s + 2] == 1 && image[s + 3] == 2 &&
                image[s + 4] == 0x10 && image[s + 5] == 0x1e && image[s + 6] == 0 &&
                image[s + 7] == 0x10 && image[s + 8] == 0x1e && image[s + 9] == 0 &&
                (image[s + 10] == 0x08 || image[s + 10] == 0x18);
        }

        // Byte size of a primitive element type, or 0.
        internal static int Size(int element) =>
            element == 0x02 || element == 0x04 || element == 0x05 ? 1 :
            element == 0x03 || element == 0x06 || element == 0x07 ? 2 :
            element == 0x08 || element == 0x09 || element == 0x0c ? 4 :
            element == 0x0a || element == 0x0b || element == 0x0d ? 8 : 0;

        // Evaluation-stack type of a primitive element type.
        internal static int StackType(int element) =>
            element == 0x0c ? F32 : element == 0x0d ? F64 : Size(element) == 8 ? I64 : I32;

        // [from] -> [to]
        internal static int Emit(byte[] code, int used, int from, int to)
        {
            int source = StackType(from), target = StackType(to);
            if (source != target)
            {
                code[used++] = (byte)CoreScalarBitCast.Opcode(source, target);
                return used;
            }
            if (to == 0x02 || to == 0x05)
            {
                used = BranchWasm.Const(code, used, 0xff);
                code[used++] = 0x71; // i32.and
            }
            else if (to == 0x04) code[used++] = 0xc0; // i32.extend8_s
            else if (to == 0x03 || to == 0x07)
            {
                used = BranchWasm.Const(code, used, 0xffff);
                code[used++] = 0x71;
            }
            else if (to == 0x06) code[used++] = 0xc1; // i32.extend16_s
            return used;
        }
    }
}
