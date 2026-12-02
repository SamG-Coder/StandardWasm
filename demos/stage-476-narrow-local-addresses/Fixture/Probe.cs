using System;

namespace NarrowLocalAddresses;

// #401 sweep: `&local` for a bool, char, (s)byte or (u)short local (CompareInfo.NlsGetSortHandle
// passes `&c` of a char local to LCMapStringEx) was reported as malformed (-1). Each local now has
// a frame slot of its exact width, so pointer writes of that width and ordinary loads agree, with
// sign extension for the signed types.
public static unsafe class Probe
{
    public static int CharLocal()
    {
        char c = 'a';
        char* p = &c;
        *p = (char)(*p + 2);
        c++;
        return c * 1000 + *p;
    }

    public static int ByteLocal()
    {
        byte b = 250;
        byte* p = &b;
        *p += 10; // wraps to 4
        return b * 1000 + *p;
    }

    // A one-byte write into a slot that held -1 must read back as the written value: a wider slot
    // would keep the old sign bits.
    public static int SignedByteLocal()
    {
        sbyte s = -1;
        sbyte* p = &s;
        *p = 5;
        int afterWrite = s;
        *p = -100;
        return afterWrite * 1000 + s;
    }

    public static int ShortLocal()
    {
        short s = -2;
        short* p = &s;
        *(byte*)p = 0x10; // low byte only: 0xFF10 = -240
        return s;
    }

    public static int UnsignedShortLocal()
    {
        ushort u = 65535;
        ushort* p = &u;
        *p = (ushort)(*p - 5);
        u++;
        return u;
    }

    public static int BoolLocal()
    {
        bool flag = false;
        bool* p = &flag;
        *p = true;
        int result = flag ? 1 : 0;
        *(byte*)p = 0;
        return result * 10 + (flag ? 1 : 0);
    }

    private static void Upper(char* text, int count)
    {
        for (int i = 0; i < count; i++) text[i] = (char)(text[i] - 32);
    }

    private static void Store(short* value) => *value = -300;

    public static int CalleeWrites()
    {
        char c = 'q';
        short s = 7;
        Upper(&c, 1);
        Store(&s);
        return c * 10000 + s;
    }

    // NlsGetSortHandle's shape: the address of a char local passed straight to a call.
    private static int Measure(char* text, int count) => count * 1000 + text[0];

    public static int CompareInfoShape()
    {
        char a = 'a';
        return Measure(&a, 1);
    }
}
