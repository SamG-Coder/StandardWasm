using System;
using System.Runtime.InteropServices;

namespace PinnedCharacterParameters
{
    // CoreLib's Interop.Kernel32.GetEnvironmentVariable pins its `ref char` buffer parameter and
    // passes the pointer to the P/Invoke. Environment.GetEnvironmentVariable first offers a
    // stackalloc buffer (native memory) and grows into an ArrayPool char[] (a managed owner) for
    // longer values.
    public static class Kernels
    {
        public const string ShortName = "STANDARDWASM_436_SHORT", LongName = "STANDARDWASM_436_LONG",
            MissingName = "STANDARDWASM_436_MISSING";

        private static unsafe char* escaped;

        [DllImport("kernel32", EntryPoint = "GetEnvironmentVariableW", ExactSpelling = true)]
        private static extern unsafe uint GetVariable(char* name, char* buffer, uint size);

        // The CoreLib shape over an ordinary library's own P/Invoke.
        private static unsafe uint Read(string name, ref char buffer, uint size)
        {
            fixed (char* text = name)
            fixed (char* target = &buffer)
            {
                return GetVariable(text, target, size);
            }
        }

        private static int Digest(char[] value, int count)
        {
            int hash = count;
            for (int i = 0; i < count; i++) hash = unchecked(hash * 31 + value[i]);
            return hash;
        }

        private static int Digest(ReadOnlySpan<char> value)
        {
            int hash = value.Length;
            for (int i = 0; i < value.Length; i++) hash = unchecked(hash * 31 + value[i]);
            return hash;
        }

        // A stackalloc buffer: the pinned reference is native memory, passed through as is.
        public static int StackBuffer()
        {
            Span<char> buffer = stackalloc char[128];
            uint length = Read(ShortName, ref MemoryMarshal.GetReference(buffer), (uint)buffer.Length);
            return Digest(buffer.Slice(0, (int)length));
        }

        public static int MissingVariable()
        {
            Span<char> buffer = stackalloc char[16];
            return (int)Read(MissingName, ref MemoryMarshal.GetReference(buffer), (uint)buffer.Length);
        }

        // A managed array owner (an ArrayPool char[] in CoreLib), written by the native callee.
        public static int ArrayBuffer()
        {
            var buffer = new char[512];
            buffer[511] = '#';
            uint length = Read(LongName, ref MemoryMarshal.GetArrayDataReference(buffer), 511);
            return Digest(buffer, (int)length + 1) * 31 + buffer[511];
        }

        // The buffer is too small: the callee returns the required size and writes nothing.
        public static int SmallArrayBuffer()
        {
            var buffer = new char[4];
            buffer[0] = 'x';
            uint required = Read(LongName, ref MemoryMarshal.GetArrayDataReference(buffer), (uint)buffer.Length);
            return (int)required * 1000 + buffer[0];
        }

        // The pointer escapes the pin: still a located diagnostic.
        public static unsafe int RejectEscapingPointer()
        {
            var buffer = new char[8];
            fixed (char* target = &buffer[0])
            {
                escaped = target;
            }
            return 0;
        }
    }
}
