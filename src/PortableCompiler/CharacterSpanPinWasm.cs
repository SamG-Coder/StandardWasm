using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #273, decision 0112: a proved read-only pin of a char span (PinCharacterSpan),
    // [span view] -> [native address].
    //
    // - A default (null) view gives address 0, as &MemoryMarshal.GetReference(default) is null.
    // - A native view (null owner) already lives in linear memory, so its offset is the address,
    //   as NativeSpanPins gives for pins of native spans.
    // - A managed view (a string's or array's Chars) is copied into a fresh shadow-stack block of the
    //   frame (decision 0065), as decision 0077 copies a pinned string. ReadOnlyStringPins proved
    //   that nothing writes through the pointer, so the copy is never written back. The block keeps one
    //   extra zero unit, so an empty view still gets a non-null address.
    //
    // The copy indexes the owner array within the view's own verified range, so it raises no managed
    // exception.
    //
    // Lane C2 (#329): ReadOnlySpan<char>.GetPinnableReference() (NullWhenEmpty) returns a null reference for an
    // empty view, so its address is 0 whatever the view's storage. A guarded pin (decision 0112's DrawTextExW
    // amendment) passes the copy to a native input that writes it back only under one flag bit of an unmodified
    // parameter; on a managed view that bit traps before the copy, since the CLR would have written the owner.
    internal static class CharacterSpanPinWasm
    {
        internal const int Capacity = StackAllocationWasm.Capacity + 256;

        // records[pin + 1] of PinCharacterSpan: bit 0 NullWhenEmpty; bits 1-15 the guarded local + 1; bits 16-20 the bit.
        internal const int NullWhenEmpty = 1;

        // records[pin + 1] bit 21 (lane D, #232, Stage 894): the pointer reaches a NUL-terminated input
        // (GdipCreateFontFamilyFromName's name), so a managed view's copy runs from the view's start to the end of its owner,
        // then the zero unit. On the CLR the native function reads on past the view to the owning string's own terminator.
        internal const int ToOwnerEnd = 1 << 21;

        internal static int Guard(int local, int bit) => (local + 1) << 1 | bit << 16;

        internal static int GuardedLocal(int options) => ((options >> 1) & 0x7fff) - 1;

        internal static int Pin(byte[] code, int used, int view, int chars, int length, int index, int address,
            int sp, int stackBase, int stackLimit, int scratch, int options = 0)
        {
            used = Local(code, Const(code, used, 0), 0x21, address);
            used = Local(code, used, 0x20, view);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x45; // i32.eqz
            code[used++] = 0x04; code[used++] = 0x40; // a non-default view
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xd1; // ref.is_null: a native view
            code[used++] = 0x04; code[used++] = 0x40;
            used = Local(code, SpanWasm.LoadField(code, used, view, 1), 0x21, address);
            code[used++] = 0x05; // else: a managed view over Chars
            int guarded = GuardedLocal(options);
            if (guarded >= 0)
            {
                used = Local(code, used, 0x20, guarded);
                used = Const(code, used, 1 << ((options >> 16) & 31));
                code[used++] = 0x71; // i32.and
                code[used++] = 0x04; code[used++] = 0x40;
                code[used++] = 0x00; // unreachable: the native call would write the owner through the copy
                code[used++] = 0x0b;
            }

            if ((options & ToOwnerEnd) != 0)
            {
                // length = owner.Length - view offset: the characters a terminated read can reach.
                used = SpanWasm.LoadField(code, used, view, 0);
                code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (non-null) Chars
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Chars));
                code[used++] = 0xfb; code[used++] = 0x0f; // array.len
                used = SpanWasm.LoadField(code, used, view, 1);
                code[used++] = 0x6b; // i32.sub
                used = Local(code, used, 0x22, length);
            }
            else used = Local(code, SpanWasm.Length(code, used, view), 0x22, length);
            used = Const(code, used, 1);
            code[used++] = 0x6a; // one extra unit, zero because StackAllocationWasm.Allocate memory.fills the block
            used = Const(code, used, 1);
            code[used++] = 0x74; // i32.shl: two bytes per unit
            used = Local(code, used, 0x21, index); // the index local holds the byte size until the copy
            used = StackAllocationWasm.Allocate(code, used, sp, stackBase, stackLimit, index, address, scratch);
            used = SpanWasm.LoadField(code, used, view, 0);
            code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (non-null) Chars
            used = WasmBinary.Signed(code, used, WasmBinary.HeapType(Chars));
            used = Local(code, used, 0x21, chars);

            used = Local(code, Const(code, used, 0), 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40; // copy block
            code[used++] = 0x03; code[used++] = 0x40; // copy loop
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x0d; code[used++] = 1; // done
            used = Local(code, used, 0x20, address);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x74;
            code[used++] = 0x6a; // address + 2 * index
            used = Local(code, used, 0x20, chars);
            used = SpanWasm.LoadField(code, used, view, 1);
            used = Local(code, used, 0x20, index);
            code[used++] = 0x6a; // offset + index
            used = Gc(code, used, 0x0d, Chars); // array.get_u
            used = LinearMemoryWasm.Store(code, used, 0x53); // stind.i2
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // loop
            code[used++] = 0x0b; // block
            code[used++] = 0x0b; // managed view
            if ((options & NullWhenEmpty) != 0)
            {
                used = SpanWasm.Length(code, used, view);
                code[used++] = 0x45; // i32.eqz
                code[used++] = 0x04; code[used++] = 0x40;
                used = Local(code, Const(code, used, 0), 0x21, address);
                code[used++] = 0x0b;
            }
            code[used++] = 0x0b; // non-default view
            return used;
        }
    }
}
