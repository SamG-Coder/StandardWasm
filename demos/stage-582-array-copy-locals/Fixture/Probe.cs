using System;

namespace ArrayCopyLocals;

// Decision 0105 (G5 amendment): Array.Copy between packed arrays (byte/bool/sbyte share one Wasm
// vector, char/short/ushort another) is lowered only when both arrays' CLI element types are proved
// equal. Arrays in locals and array initializers are now proved from their producers.
public static class Probe
{
    private static readonly char[] s_letters = { 'a', 'b', 'c', 'd' };

    private static int Hash(char[] values)
    {
        int hash = values.Length;
        foreach (char value in values) hash = hash * 31 + value;
        return hash;
    }

    public static int FieldToLocal()
    {
        var destination = new char[6];
        Array.Copy(s_letters, destination, 4);
        return Hash(destination);
    }

    public static int LocalToLocalWithOffsets()
    {
        char[] source = { 'x', 'y', 'z' };
        var destination = new char[5];
        Array.Copy(source, 1, destination, 2, 2);
        return Hash(destination);
    }

    public static int InitializedBytes()
    {
        byte[] source = { 1, 2, 3, 250, 7, 9, 11 };
        byte[] destination = new byte[7];
        Array.Copy(source, destination, 7);
        int hash = 0;
        foreach (byte value in destination) hash = hash * 31 + value;
        return hash;
    }

    public static int Booleans()
    {
        bool[] source = { true, false, true };
        var destination = new bool[4];
        Array.Copy(source, 0, destination, 1, 3);
        return (destination[0] ? 1 : 0) + (destination[1] ? 10 : 0) + (destination[2] ? 100 : 0) + (destination[3] ? 1000 : 0);
    }

    public static int ReassignedLocal()
    {
        var destination = new short[3];
        short[] source = { -1, 2, -3 };
        if (source.Length > 2) destination = new short[4];
        Array.Copy(source, destination, 3);
        return destination.Length * 1000 + destination[0] + destination[2] * 10 + source[1] * 100;
    }

    public static int OverlappingSelfCopy()
    {
        char[] buffer = { 'a', 'b', 'c', 'd', 'e' };
        Array.Copy(buffer, 0, buffer, 1, 4);
        return Hash(buffer);
    }

    // Diagnosed: char[] and ushort[] share a vector, and the CLR throws ArrayTypeMismatchException.
    public static int MismatchedElements()
    {
        char[] source = { 'a' };
        var destination = new ushort[1];
        try { Array.Copy(source, destination, 1); return destination[0]; }
        catch (ArrayTypeMismatchException) { return -1; }
    }

    // Diagnosed: a local assigned from an arbitrary call has no proved element type.
    private static byte[] Make(int length) => new byte[length];
    public static int UnprovedLocal()
    {
        byte[] source = { 4, 5 };
        byte[] destination = Make(2);
        Array.Copy(source, destination, 2);
        return destination[1];
    }
}
