namespace OverloadedEntry
{
    // A public entry point that shares its name with a private overload. Demo runners look the
    // entry up by name (MethodNames.FindRow); the one public static method is the entry.
    public static class Entries
    {
        public static int Sum(int value) => Sum(value, 2) + Sum(value, 3);

        private static int Sum(int value, int scale) => value * scale + 1;
    }

    public static class EntryDemo
    {
        public static byte[] CreateBytes(int length) => new byte[length];
        public static void SetByte(byte[] data, int index, int value) => data[index] = unchecked((byte)value);
        public static int ReadByte(byte[] data, int index) => data[index];
        public static int FindRow(byte[] image, byte[] name) => PeLibrary.MethodNames.FindRow(image, name);
        public static int Compile(byte[] image, int row, byte[] output) =>
            PortableCompiler.MethodCompiler.Compile(image, row, output);
    }
}
