namespace GenericByteObjects;

// Swarm G7 (#329): ldobj/stobj !!T through a T* with T = byte, the shape of CoreLib's UTF-8
// Number.UInt32ToDecChars<byte> (`*(--bufferEnd) = TChar.CastFrom(...)`).
public static unsafe class Probe
{
    private static void Store<T>(T* address, T value) where T : unmanaged => *address = value;

    private static T Load<T>(T* address) where T : unmanaged => *address;

    // Writes decimal digits backwards from the end of the buffer, as UInt32ToDecChars does.
    private static T* WriteDigits<T>(T* end, uint value, T[] digits) where T : unmanaged
    {
        do
        {
            *(--end) = digits[value % 10];
            value /= 10;
        }
        while (value != 0);
        return end;
    }

    public static int StoreAndLoadBytes()
    {
        byte* buffer = stackalloc byte[16];
        for (int i = 0; i < 16; i++) Store(buffer + i, (byte)(i * 37 + 5));
        int hash = 0;
        for (int i = 0; i < 16; i++) hash = hash * 31 + Load(buffer + i);
        return hash;
    }

    public static int HighBytesZeroExtend()
    {
        byte* buffer = stackalloc byte[2];
        Store(buffer, (byte)200);
        Store(buffer + 1, (byte)255);
        return Load(buffer) * 1000 + Load(buffer + 1);
    }

    public static int Utf8Digits()
    {
        var digits = new byte[10];
        for (int i = 0; i < 10; i++) digits[i] = (byte)('0' + i);
        byte* buffer = stackalloc byte[12];
        byte* end = buffer + 12;
        byte* start = WriteDigits(end, 4096013u, digits);
        int result = (int)(end - start);
        for (byte* p = start; p < end; p++) result = result * 10 + (*p - '0');
        return result;
    }

    public static int Utf16DigitsStillWork()
    {
        var digits = new char[10];
        for (int i = 0; i < 10; i++) digits[i] = (char)('0' + i);
        char* buffer = stackalloc char[12];
        char* end = buffer + 12;
        char* start = WriteDigits(end, 70809u, digits);
        int result = (int)(end - start);
        for (char* p = start; p < end; p++) result = result * 10 + (*p - '0');
        return result;
    }
}
