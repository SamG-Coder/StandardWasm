using System.IO;
using System.Reflection;

namespace TypedResourceStreamsFixture
{
    // Stage 783 (#232, swarm G4). System.Drawing.Icon(Type, string) opens its image with
    // type.Module.Assembly.GetManifestResourceStream(type, name): the (Type, string) overload, which prefixes the
    // type's namespace and calls the (string) overload through Assembly's virtual slot.
    public static class Kernels
    {
        // -1 for a missing resource; otherwise the length and the first byte, so the right stream is proven.
        private static int Describe(Stream stream)
        {
            if (stream == null) return -1;
            using (stream) return (int)stream.Length * 1000 + stream.ReadByte();
        }

        public static int IconShape() =>
            Describe(typeof(Kernels).Module.Assembly.GetManifestResourceStream(typeof(Kernels), "greeting.txt"));

        public static int TypedOnAssembly() =>
            Describe(typeof(Kernels).Assembly.GetManifestResourceStream(typeof(Kernels), "greeting.txt"));

        public static int TypedMissing() =>
            Describe(typeof(Kernels).Module.Assembly.GetManifestResourceStream(typeof(Kernels), "absent.txt"));

        // UnmanagedMemoryStream.ReadByte reads its nuint position as Volatile.Read(ref _position): the address of an
        // nuint class field, the same native-word location as an nint field's.
        private sealed class Cursor { public nuint Position = 9; public nint Signed = -4; }

        public static int NativeUnsignedFieldAddress()
        {
            var cursor = new Cursor();
            ref nuint position = ref cursor.Position;
            position += 3;
            return (int)System.Threading.Volatile.Read(ref cursor.Position) * 100 + (int)System.Threading.Volatile.Read(ref cursor.Signed);
        }

        public static int ByFullName() =>
            Describe(typeof(Kernels).Assembly.GetManifestResourceStream("TypedResourceStreamsFixture.greeting.txt"));
    }
}
