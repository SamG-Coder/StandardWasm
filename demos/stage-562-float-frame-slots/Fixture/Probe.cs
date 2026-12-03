namespace FloatFrameSlots;

// Swarm G1 (#329): `&local` for a float or double local or parameter converted to a pointer, as
// System.Drawing's Font.GetHeight passes `&height` to GdipGetFontHeight(font, graphics, float*).
// That site and its GetSize/DpiY siblings stopped about 20 reached WinForms methods.
public static unsafe class Probe
{
    private static void WriteHeight(float* height) => *height = 13.796875f;

    private static void Scale(double* value, double by) => *value *= by;

    // Font.GetHeight's shape: an out-pointer to a float local.
    public static int FloatOutPointer()
    {
        float height = 0;
        WriteHeight(&height);
        return (int)(height * 1024);
    }

    public static int DoubleThroughPointer()
    {
        double total = 1.25;
        for (int i = 0; i < 4; i++) Scale(&total, 1.5 + i);
        return (int)(total * 100);
    }

    // A parameter's slot starts as the argument; later reads see the pointer's write.
    private static float Halve(float value)
    {
        float* p = &value;
        *p = *p / 2;
        return value + 1;
    }

    public static int FloatParameter() => (int)(Halve(9.5f) * 100);

    // The slot holds the IEEE bits: an int view of a float local reads and writes them exactly,
    // including a NaN payload.
    public static int FloatBits()
    {
        float f = -2.5f;
        int bits = *(int*)&f;
        *(int*)&f = 0x7fc12345;
        int nan = *(int*)&f;
        return bits ^ nan ^ (float.IsNaN(f) ? 1 : 0);
    }

    public static int DoubleBits()
    {
        double d = 1.0 / 3;
        long bits = *(long*)&d;
        *(long*)&d = 0x400921FB54442D18; // Math.PI
        return (int)(bits >> 20) ^ (int)(d * 1000000);
    }
}
