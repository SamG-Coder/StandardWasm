using System;

namespace ParameterAddresses;

public struct Pair { public int A, B; }
public struct Wide { public long L; public int I; public double D; }

// Issue #317: taking an unmanaged pointer to a parameter (`&param`: ldarga; conv.u) was reported
// as malformed (-1). Each case takes the address of a parameter and reads or writes through it.
public unsafe class Probe
{
    private static int ReadInt(int value) { int* p = &value; return *p; }
    public static int IntParameter() => ReadInt(7);

    private static int WriteInt(int value) { int* p = &value; *p = *p * 3 + 1; return value; }
    public static int IntWriteBack() => WriteInt(13);

    private static int ReadThroughParameter(Pair pair) { Pair* p = &pair; return p->A + p->B; }
    public static int StructParameter() => ReadThroughParameter(new Pair { A = 3, B = 4 });

    private static int WriteStruct(Pair pair) { Pair* p = &pair; p->A = 40; p->B += 2; return pair.A * 100 + pair.B; }
    public static int StructWriteBack() => WriteStruct(new Pair { A = 3, B = 4 });

    private static long ReadLong(long value) { long* p = &value; *p += 1; return value; }
    public static int LongParameter() => (int)(ReadLong(0x1_0000_0005L) >> 1);

    private static double Mix(Wide wide, int scale)
    {
        Wide* p = &wide; int* s = &scale;
        p->L += *s; p->D *= *s; *s = 1;
        return wide.L + wide.I + wide.D + scale;
    }
    public static int WideParameter() => (int)Mix(new Wide { L = 10, I = 20, D = 1.5 }, 4);

    private static void Bump(int* p) => *p += 5;
    private static int PassAlong(int value) { Bump(&value); Bump(&value); return value; }
    public static int AddressPassedToCallee() => PassAlong(1);

    private int field;
    private int Instance(int value) { int* p = &value; *p += field; return value; }
    public static int InstanceMethodParameter() => new Probe { field = 9 }.Instance(5);

    // A float parameter has no native cell yet: a located -2 at the ldarga, never -1.
    private static float ReadFloat(float value) { float* p = &value; return *p; }
    public static int FloatParameter() => (int)ReadFloat(2.5f);

    // Caller's argument is unaffected: parameters are copies.
    public static int CallerUnchanged() { int x = 6; WriteInt(x); var pr = new Pair { A = 1, B = 2 }; WriteStruct(pr); return x * 10 + pr.A + pr.B; }
}
