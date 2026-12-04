using System;
using System.IO;

namespace ResourceStreamReadsFixture
{
    // Stage 786 (#232, swarm G4). System.Drawing.Icon(Stream) reads its image from a manifest resource stream, an
    // UnmanagedMemoryStream over the module's resource bytes. Every Stream.Read lands in
    // UnmanagedMemoryStream.ReadCore, which copies with `SpanHelpers.Memmove(ref GetReference(buffer),
    // ref *(_mem + position), (nuint)n)`: a native address as a `ref byte`.
    public static class Kernels
    {
        private static Stream Open() => typeof(Kernels).Assembly.GetManifestResourceStream("ResourceStreamReadsFixture.payload.bin");

        // A polynomial hash of `count` bytes, so every byte and its position matter.
        private static int Hash(byte[] bytes, int count)
        {
            int hash = 17;
            for (int i = 0; i < count; i++) hash = unchecked(hash * 31 + bytes[i]);
            return hash;
        }

        public static int ReadWhole()
        {
            using (Stream stream = Open())
            {
                var bytes = new byte[64];
                int read = stream.Read(bytes, 0, bytes.Length);
                return read * 1000 + (Hash(bytes, read) & 0x3ff);
            }
        }

        public static int ReadIntoOffset()
        {
            using (Stream stream = Open())
            {
                var bytes = new byte[8];
                int read = stream.Read(bytes, 3, 4);
                return read * 1000000 + bytes[2] * 10000 + bytes[3] * 100 + bytes[6];
            }
        }

        public static int ReadSpanChunks()
        {
            using (Stream stream = Open())
            {
                Span<byte> chunk = stackalloc byte[5];
                int total = 0, hash = 0, read;
                while ((read = stream.Read(chunk)) > 0)
                {
                    total += read;
                    for (int i = 0; i < read; i++) hash = unchecked(hash * 31 + chunk[i]);
                }
                return total * 1000 + (hash & 0x3ff);
            }
        }

        public static int SeekThenRead()
        {
            using (Stream stream = Open())
            {
                stream.Seek(-6, SeekOrigin.End);
                var bytes = new byte[10];
                int read = stream.Read(bytes, 0, bytes.Length);
                return read * 1000 + bytes[0] + bytes[read - 1];
            }
        }

        // The reverse direction: UnmanagedMemoryStream.WriteCore copies a managed span into native memory, and a read
        // copies it back out.
        public static unsafe int WriteThenRead()
        {
            byte* memory = stackalloc byte[8];
            var stream = new UnmanagedMemoryStream(memory, 0, 8, FileAccess.ReadWrite);
            stream.Write(new byte[] { 9, 8, 7, 6, 5 }, 1, 4);
            stream.Position = 1;
            var bytes = new byte[3];
            int read = stream.Read(bytes, 0, 3);
            return read * 1000 + bytes[0] * 100 + bytes[1] * 10 + bytes[2] + memory[0] * 10000;
        }
    }
}
