using System;
using System.Runtime.CompilerServices;

namespace PointerByrefArguments;

// Sweep of #329: `ref *p` passes an unmanaged pointer where a managed byref parameter is expected
// (valid, unverifiable IL; CoreLib's Number.WriteTwoDigits does it with Unsafe.CopyBlockUnaligned).
public static unsafe class Probe
{
    private static int ReadRef(ref int value) => value;
    private static void Bump(ref int value) => value += 5;

    public static int PointerAsByrefRead()
    {
        int* p = stackalloc int[2];
        p[0] = 11; p[1] = 31;
        return ReadRef(ref *p) + ReadRef(ref p[1]);
    }

    public static int PointerAsByrefWrite()
    {
        int* p = stackalloc int[1];
        *p = 2;
        Bump(ref *p);
        return *p;
    }

    public static int CopyBlockToPointer()
    {
        byte* destination = stackalloc byte[4];
        byte[] source = { 1, 2, 3, 4 };
        Unsafe.CopyBlockUnaligned(ref *destination, ref source[0], 4);
        return destination[0] + destination[1] * 10 + destination[2] * 100 + destination[3] * 1000;
    }

    public static int CopyBlockBetweenArrays()
    {
        byte[] source = { 1, 2, 3, 4 }, destination = new byte[4];
        Unsafe.CopyBlockUnaligned(ref destination[0], ref source[0], 4);
        return destination[0] + destination[3] * 1000;
    }

    // `fixed (T* p = &refParameter)`, the P/Invoke wrapper shape (SystemParametersInfo with a
    // NONCLIENTMETRICSW, GetCurrentProcessorNumberEx). The byref may view a managed struct that
    // the method also writes through the managed reference while it is pinned.
    public struct Metrics { public int Size, Value; }

    private static int Fill(ref Metrics metrics)
    {
        fixed (Metrics* p = &metrics)
        {
            metrics.Size = sizeof(Metrics);
            p->Value = p->Size * 3;
        }
        return metrics.Value;
    }

    public static int PinnedByrefParameter()
    {
        var metrics = new Metrics();
        return Fill(ref metrics) * 100 + metrics.Size;
    }
}
