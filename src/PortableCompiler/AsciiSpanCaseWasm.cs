using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #273: the AsciiChangeCase record (see AsciiCaseConversions for the CLR contract).
    //   [ReadOnlySpan<char> source, Span<char> destination, int& charsWritten] -> [OperationStatus]
    //   [Span<char> value, int& charsWritten] -> [OperationStatus]                (in place)
    //
    // Views are (owner, start, length). A managed view indexes its Chars owner at start + i; a native view
    // (null owner) holds a linear-memory byte address in start. Every index used is below
    // min(source.Length, destination.Length), so the element accesses are in range by construction.
    internal static class AsciiSpanCaseWasm
    {
        internal const int Capacity = 1024;

        // result, count and index are i32 locals; character is reused for the current unit and the status.
        internal static int Convert(byte[] code, int used, int source, int destination, int location, int character,
            int count, int index, bool nativeViews, int mode, int throwFunction, int resource,
            int fixupStart, ValueFieldProjections projections)
        {
            bool inPlace = (mode & AsciiCaseConversions.InPlace) != 0;
            if (inPlace) source = destination;
            else used = OverlapCheck(code, used, source, destination, throwFunction, resource);

            // count = min(source.Length, destination.Length)
            used = SpanWasm.Length(code, used, source);
            used = SpanWasm.Length(code, used, destination);
            used = SpanWasm.Length(code, used, source);
            used = SpanWasm.Length(code, used, destination);
            code[used++] = 0x4d; // i32.le_u
            code[used++] = 0x1b; // select
            used = Local(code, used, 0x21, count);

            used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // stop
            code[used++] = 0x03; code[used++] = 0x40; // loop
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x0d; code[used++] = 1;
            used = CharacterSpanSearchWasm.Read(code, used, source, index, nativeViews);
            used = Local(code, used, 0x22, character);
            used = Const(code, used, 0x80);
            code[used++] = 0x4f; // i32.ge_u: a non-ASCII unit stops before anything is written
            code[used++] = 0x0d; code[used++] = 1;
            used = Write(code, used, destination, index, character, nativeViews, (mode & AsciiCaseConversions.Upper) != 0);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // stop

            // charsWritten = index
            used = ValueFieldProjectionWasm.Write(code, used, fixupStart, location, index, Ints, Int32Location, projections);

            // status = index != count ? InvalidData : source.Length > destination.Length ? DestinationTooSmall : Done
            used = Const(code, used, AsciiCaseConversions.InvalidData);
            if (inPlace) used = Const(code, used, AsciiCaseConversions.Done);
            else
            {
                used = Const(code, used, AsciiCaseConversions.DestinationTooSmall);
                used = Const(code, used, AsciiCaseConversions.Done);
                used = SpanWasm.Length(code, used, source);
                used = SpanWasm.Length(code, used, destination);
                code[used++] = 0x4b; // i32.gt_u
                code[used++] = 0x1b; // select
            }
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, count);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x1b; // select
            return Local(code, used, 0x21, character);
        }

        // MemoryExtensions.Overlaps(AsBytes(source), AsBytes(destination)): both non-empty, one owner (a
        // managed array, or linear memory for two native views) and intersecting ranges. Managed ranges are in
        // elements of the shared Chars owner; native ranges are in bytes, two per unit.
        private static int OverlapCheck(byte[] code, int used, int source, int destination, int throwFunction, int resource)
        {
            used = SpanWasm.Length(code, used, source);
            code[used++] = 0x45; // i32.eqz
            used = SpanWasm.Length(code, used, destination);
            code[used++] = 0x45;
            code[used++] = 0x72; // i32.or: either empty
            code[used++] = 0x45;
            code[used++] = 0x04; code[used++] = 0x40; // both non-empty
            used = SpanWasm.LoadField(code, used, source, 0);
            used = SpanWasm.LoadField(code, used, destination, 0);
            code[used++] = 0xd3; // ref.eq (two null owners are both linear memory)
            code[used++] = 0x04; code[used++] = 0x40;
            // source.start < destination.start + destination.extent && destination.start < source.start + source.extent
            used = SpanWasm.LoadField(code, used, source, 1);
            used = SpanWasm.LoadField(code, used, destination, 1);
            used = Extent(code, used, destination);
            code[used++] = 0x6a;
            code[used++] = 0x49; // i32.lt_u
            used = SpanWasm.LoadField(code, used, destination, 1);
            used = SpanWasm.LoadField(code, used, source, 1);
            used = Extent(code, used, source);
            code[used++] = 0x6a;
            code[used++] = 0x49;
            code[used++] = 0x71; // i32.and
            code[used++] = 0x04; code[used++] = 0x40;
            // ThrowHelper.ThrowInvalidOperationException(ExceptionResource.InvalidOperation_SpanOverlappedOperation)
            used = Const(code, used, resource);
            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, throwFunction);
            code[used++] = 0x00; // unreachable: the helper always throws
            code[used++] = 0x0b;
            code[used++] = 0x0b; // same owner
            code[used++] = 0x0b; // both non-empty
            return used;
        }

        // The view's length in the units of its start field: elements for a managed view, bytes for a native one.
        private static int Extent(byte[] code, int used, int view)
        {
            used = SpanWasm.Length(code, used, view);
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x74; // i32.shl: a native view doubles its unit count
            return used;
        }

        // destination[index] = ASCII-converted character (only 'a'..'z' or 'A'..'Z' change, by 0x20).
        private static int Write(byte[] code, int used, int view, int index, int character, bool nativeViews, bool upper)
        {
            if (nativeViews)
            {
                used = SpanWasm.LoadField(code, used, view, 0);
                code[used++] = 0xd1; // a null owner denotes native backing
                code[used++] = 0x04; code[used++] = 0x40;
                used = NativeCharacterViewWasm.GuardBase(code, used, view);
                used = NativeCharacterViewWasm.LinearAddress(code, used, view, index);
                used = Converted(code, used, character, upper);
                used = LinearMemoryWasm.Store(code, used, 0x53); // stind.i2
                code[used++] = 0x05;
            }
            used = SpanWasm.CheckedArrayAddress(code, used, Chars, view, index);
            used = Converted(code, used, character, upper);
            used = Gc(code, used, 0x0e, Chars); // array.set
            if (nativeViews) code[used++] = 0x0b;
            return used;
        }

        // upper: c - (((c - 'a') <u 26) << 5); lower: c + (((c - 'A') <u 26) << 5)
        private static int Converted(byte[] code, int used, int character, bool upper)
        {
            used = Local(code, used, 0x20, character);
            used = Local(code, used, 0x20, character);
            used = Const(code, used, upper ? 'a' : 'A');
            code[used++] = 0x6b;
            used = Const(code, used, 26);
            code[used++] = 0x49; // i32.lt_u
            used = Const(code, used, 5);
            code[used++] = 0x74; // i32.shl
            code[used++] = upper ? (byte)0x6b : (byte)0x6a;
            return used;
        }
    }
}
