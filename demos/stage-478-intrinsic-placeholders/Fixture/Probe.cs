using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace IntrinsicPlaceholders;

// CoreLib JIT intrinsics whose IL body only calls the method itself. Interlocked.MemoryBarrier
// compiles to an exact no-op in a single-threaded module. A user call to GetArrayDataReference
// is already lowered at the call site, so its self-calling body is never compiled.
public static class Probe
{
    private static int shared;

    public static int MemoryBarrier()
    {
        shared = 41;
        Interlocked.MemoryBarrier();
        return shared + 1;
    }

    // A barrier inside a loop that also writes and reads the shared field.
    public static int BarrierLoop()
    {
        int total = 0;
        for (int i = 0; i < 5; i++)
        {
            shared = i * 3;
            Interlocked.MemoryBarrier();
            total = total * 10 + shared;
        }
        return total;
    }

    public static int ArrayDataReference()
    {
        int[] values = { 7, 8, 9 };
        return MemoryMarshal.GetArrayDataReference(values) + values.Length;
    }

    // Math.ReciprocalEstimate's CoreLib body only calls itself (the JIT supplies the instruction). It
    // used to compile to an endless recursion, then was the located -2 at that self call; Stage 776's
    // IntrinsicEstimates now writes its exact 1 / x body.
    public static int ReciprocalEstimate() => (int)(Math.ReciprocalEstimate(4.0) * 1000);
}
