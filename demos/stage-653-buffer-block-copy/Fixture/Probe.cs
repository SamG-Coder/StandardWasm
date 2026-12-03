using System;

namespace BufferBlockCopy;

// Buffer.BlockCopy as MemoryStream.Read and Write call it: byte arrays, byte offsets and counts.
public static class Probe
{
    // 1 = ArgumentNullException, 2 = ArgumentOutOfRangeException, 3 = ArgumentException.
    static int Outcome(byte[] source, int sourceOffset, byte[] target, int targetOffset, int count)
    {
        try
        {
            Buffer.BlockCopy(source, sourceOffset, target, targetOffset, count);
            int sum = 0;
            for (int i = 0; i < target.Length; i++) sum = sum * 7 + target[i];
            return sum;
        }
        catch (ArgumentNullException) { return -1; }
        catch (ArgumentOutOfRangeException) { return -2; }
        catch (ArgumentException) { return -3; }
    }

    static byte[] Bytes(int length, int start)
    {
        var bytes = new byte[length];
        for (int i = 0; i < length; i++) bytes[i] = (byte)(start + i * 3);
        return bytes;
    }

    // Copies between arrays, at offsets, zero bytes and the full length.
    public static int Copies()
    {
        int result = Outcome(Bytes(6, 1), 1, new byte[5], 2, 3);
        result = result * 31 + Outcome(Bytes(4, 9), 0, new byte[4], 0, 4);
        result = result * 31 + Outcome(Bytes(4, 9), 4, new byte[4], 4, 0);
        return result;
    }

    // Overlapping ranges in one array copy as if through a temporary (memmove), in both directions.
    public static int Overlaps()
    {
        var forward = Bytes(8, 2);
        Buffer.BlockCopy(forward, 0, forward, 2, 5);
        var backward = Bytes(8, 2);
        Buffer.BlockCopy(backward, 3, backward, 1, 5);
        int sum = 0;
        for (int i = 0; i < 8; i++) sum = sum * 5 + forward[i] * 2 + backward[i];
        return sum;
    }

    // Each failure type, and BlockCopy's order: every negative argument before either range.
    public static int Failures()
    {
        var bytes = Bytes(4, 1);
        int result = Outcome(null, 0, bytes, 0, 1);
        result = result * 10 + Outcome(bytes, 0, null, 0, 1);
        result = result * 10 + Outcome(bytes, -1, new byte[4], 0, 1);
        result = result * 10 + Outcome(bytes, 0, new byte[4], 0, -1);
        result = result * 10 + Outcome(bytes, 2, new byte[4], 0, 3);
        result = result * 10 + Outcome(bytes, 0, new byte[2], 1, 2);
        // A source range overflow and a negative destination offset: ArgumentOutOfRangeException.
        result = result * 10 + Outcome(bytes, 3, new byte[4], -1, 2);
        return result;
    }

    // BlockCopy on an int[] counts bytes, not elements: a located -2.
    public static int IntArrayDiagnostic()
    {
        var ints = new[] { 1, 2, 3 };
        var copy = new int[3];
        Buffer.BlockCopy(ints, 0, copy, 0, 12);
        return copy[2];
    }
}
