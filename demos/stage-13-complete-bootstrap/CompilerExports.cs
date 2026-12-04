namespace BootstrapLibrary
{
    public static class CompilerExports
    {
        public static byte[] CreateBytes(int length) => new byte[length];
        public static void SetByte(byte[] image, int index, int value) => image[index] = unchecked((byte)value);
        public static int ReadByte(byte[] image, int index) => image[index];
        public static int FindRow(byte[] image, byte[] name) => PeLibrary.MethodNames.FindRow(image, name);
        public static int Compile(byte[] image, int row, byte[] output) =>
            PortableCompiler.MethodCompiler.Compile(image, row, output);
        public static int CompileModule(byte[] image, byte[] entries, byte[] output) =>
            PortableCompiler.MethodCompiler.CompileExports(image, entries, output);
        public static int CompileBundle(byte[] bundle, byte[] entries, byte[] output) =>
            PortableCompiler.MethodCompiler.CompileBundle(bundle, entries, output);
        public static int[] CreateDiagnostic() => new int[PortableCompiler.CompileLocation.Size];
        public static int ReadDiagnostic(int[] location, int index) => location[index];
        public static int CompileDetailed(byte[] image, int row, byte[] output, int[] location) =>
            PortableCompiler.MethodCompiler.CompileDetailed(image, row, output, location);
        public static int CompileModuleDetailed(byte[] image, byte[] entries, byte[] output, int[] location) =>
            PortableCompiler.MethodCompiler.CompileModuleDetailed(image, entries, output, location);
        public static int CompileBundleDetailed(byte[] bundle, byte[] entries, byte[] output, int[] location) =>
            PortableCompiler.MethodCompiler.CompileBundleDetailed(bundle, entries, output, location);
        // Issue #299 (opt in): methods that need an assembly missing from the bundle compile to
        // stubs that throw the bundled CoreLib's FileNotFoundException when called. warnings
        // receives [count, then (assembly, MethodDef row, IL offset) per stubbed method].
        public static int[] CreateWarnings(int capacity) => new int[1 + 3 * capacity];
        public static int ReadWarning(int[] warnings, int index) => warnings[index];
        public static int CompileBundleDeferred(byte[] bundle, byte[] entries, byte[] output, int[] location, int[] warnings) =>
            PortableCompiler.MethodCompiler.CompileBundleDeferred(bundle, entries, output, location, warnings);
        // Decision 0180 (opt in): a method whose compile is a located -2 becomes a run-time trap that
        // throws InvalidProgramException naming it and the unsupported site. warnings receives
        // [count, then (assembly, MethodDef row, site assembly, site MethodDef row, site IL offset,
        // message length) per trap]; messages receives the traps' ASCII messages, concatenated.
        public static int[] CreateTrapWarnings(int capacity) =>
            new int[1 + PortableCompiler.MethodCompiler.TrapWarningWidth * capacity];
        public static int CompileBundleTrapping(byte[] bundle, byte[] entries, byte[] output, int[] location,
            int[] warnings, byte[] messages) =>
            PortableCompiler.MethodCompiler.CompileBundleTrapping(bundle, entries, output, location, warnings, messages);
        // Decision 0221 (opt in): as CompileBundleTrapping, but the listed methods take instruction traps.
        // methods = [count, then (bundle index, MethodDef row) pairs]; count -1 allows every method.
        public static int[] CreateTrapAllowlist(int capacity) => new int[1 + 2 * capacity];
        public static void SetTrapAllowlist(int[] methods, int index, int value) => methods[index] = value;
        public static int CompileBundleTrappingWithInstructionTraps(byte[] bundle, byte[] entries, byte[] output, int[] location,
            int[] warnings, byte[] messages, int[] methods) =>
            PortableCompiler.MethodCompiler.CompileBundleTrapping(bundle, entries, output, location, warnings, messages, false, methods);
        // Decision 0180 amendment (census discovery only): every failure but -3 is recorded as a trap.
        public static int CompileBundleCollectingStops(byte[] bundle, byte[] entries, byte[] output, int[] location,
            int[] warnings, byte[] messages) =>
            PortableCompiler.MethodCompiler.CompileBundleCollectingStops(bundle, entries, output, location, warnings, messages);
        public static int BundleModuleOrigins() => 1;
        // The low 32 bits identify the original file offset. The high bits
        // hold the byte length. A negative result is a reader diagnostic.
        public static long FindEmbeddedResource(byte[] image, byte[] utf8Name)
        {
            if (image == null || utf8Name == null) return -1;
            var methods = new int[4];
            var heaps = new int[8];
            int status = PeLibrary.CompressedTables.FindWithHeaps(image, methods, heaps);
            if (status < 0) return status;
            var range = new int[2];
            status = PeLibrary.ManifestResources.Find(image, heaps, methods, utf8Name, range);
            return status < 0 ? status : ((long)range[1] << 32) | (uint)range[0];
        }
        public static int ReadWebcilEntryToken(byte[] image)
        {
            int token = PeLibrary.WebcilLocator.ReadEntryToken(image);
            if (token < 0 || (token & 0xffffff) > PeLibrary.CompressedTables.Find(image, new int[4]))
                return -1;
            return token;
        }
        public static int BootstrapKernel(int value) => value * 2 + 1;
    }
}
