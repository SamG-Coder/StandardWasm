using System;

namespace UninitializedArrays;

// GC.AllocateUninitializedArray<T> allocates large or pinned arrays through its AllocateNewArrayWorker (the
// GC.AllocateNewArray QCall; #232 startup row). Its contents start unspecified, so each case writes every element
// before reading it.
public static class Probe
{
    static int Fill<T>(T[] array, Func<int, T> make, Func<T, int> read)
    {
        for (int i = 0; i < array.Length; i++) array[i] = make(i);
        int sum = 0;
        for (int i = 0; i < array.Length; i += 97) sum = unchecked(sum * 31 + read(array[i]));
        return sum ^ array.Length;
    }

    // Above the small-array threshold: the worker allocates.
    public static int LargeInts() => Fill(GC.AllocateUninitializedArray<int>(5000), i => i * 3, v => v);

    public static int LargeBytes() => Fill(GC.AllocateUninitializedArray<byte>(9000), i => (byte)i, v => v);

    // pinned: true always takes the worker, whatever the length.
    public static int PinnedLongs() => Fill(GC.AllocateUninitializedArray<long>(12, pinned: true), i => (long)i << 33, v => (int)(v >> 30));

    // A negative length throws OverflowException, as the allocator's own check does.
    public static int NegativeLength()
    {
        try { return GC.AllocateUninitializedArray<int>(-1, pinned: true).Length; }
        catch (OverflowException) { return -7; }
    }
}
