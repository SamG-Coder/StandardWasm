using System.Runtime.InteropServices;

namespace PackedLayouts
{
    // CsWin32's ICONDIR: three ushorts at Pack = 2, the same layout as the default (6 bytes, 2-aligned).
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct ICONDIR { public ushort idReserved; public ushort idType; public ushort idCount; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct ByteTriple { public byte A; public sbyte B; public bool C; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct Mixed4 { public short S; public int I; public char C; public float F; }

    // Pack = 2 over an int: the int moves to offset 2 and the value is 6 bytes, not 8. It must stay -2.
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct Shifted { public ushort Tag; public int Value; }

    public static unsafe class Kernels
    {
        // Managed field access, as Icon.Initialize reads idReserved, idType and idCount.
        public static long Fields()
        {
            ICONDIR header = default;
            header.idType = 1;
            header.idCount = 3;
            ByteTriple triple = new ByteTriple { A = 200, B = -5, C = true };
            Mixed4 mixed = new Mixed4 { S = -7, I = 100000, C = 'x', F = 1.5f };
            return header.idReserved + header.idType * 10L + header.idCount * 100L + triple.A * 1000L + triple.B +
                (triple.C ? 1 : 0) + mixed.S + mixed.I + mixed.C + (long)(mixed.F * 2);
        }

        public static long Sizes() => sizeof(ICONDIR) * 10000L + sizeof(ByteTriple) * 100L + sizeof(Mixed4);

        // A native view over raw bytes, as SpanReader<byte>.TryRead<ICONDIR> reads an icon file's header.
        public static long NativeView()
        {
            byte* bytes = stackalloc byte[12];
            for (int i = 0; i < 12; i++) bytes[i] = (byte)(i * 17 + 3);
            ICONDIR* header = (ICONDIR*)bytes;
            ICONDIR second = header[1];
            header->idCount = 0xBEEF;
            long sum = 0;
            for (int i = 0; i < 12; i++) sum = sum * 31 + bytes[i];
            return sum + header->idType + second.idCount;
        }

        public static long Arrays()
        {
            var entries = new ICONDIR[4];
            for (int i = 0; i < entries.Length; i++) entries[i] = new ICONDIR { idType = (ushort)i, idCount = (ushort)(i * i) };
            long sum = 0;
            foreach (ICONDIR entry in entries) sum = sum * 7 + entry.idType + entry.idCount;
            return sum;
        }

        public static long RejectShifted()
        {
            Shifted value = new Shifted { Tag = 1, Value = 2 };
            return value.Tag + value.Value + sizeof(Shifted);
        }
    }
}
