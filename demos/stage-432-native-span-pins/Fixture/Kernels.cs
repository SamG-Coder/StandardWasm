using System;
namespace NativeSpanPins
{
    // The shapes of CoreLib's Interop.Kernel32.GetMessage: a stackalloc Span<char> pinned with `fixed`
    // and handed to a native writer, and a ReadOnlySpan<char>(void*, int) view of a native buffer.
    public static unsafe class Kernels
    {
        private static int flag = 1;

        // Writes "hi!" into the buffer and returns the count, the role FormatMessage plays.
        private static int Fill(char* buffer, int capacity)
        {
            if (capacity < 3) return 0;
            buffer[0] = 'h'; buffer[1] = 'i'; buffer[2] = '!';
            return 3;
        }

        private static int Sum(ReadOnlySpan<char> text)
        {
            int total = 0;
            for (int i = 0; i < text.Length; i++) total = total * 7 + text[i];
            return total;
        }

        public static int MessageShape()
        {
            Span<char> stackBuffer = stackalloc char[256];
            int length;
            fixed (char* p = stackBuffer)
            {
                length = Fill(p, stackBuffer.Length);
            }
            Span<char> text = stackBuffer.Slice(0, length);
            return length * 1000 + text[0] * 3 + text[2]; // 3345
        }

        // The FORMAT_MESSAGE_ALLOCATE_BUFFER branch: a read-only view over native memory.
        public static int ReadOnlyNativeView()
        {
            char* buffer = stackalloc char[8];
            int length = Fill(buffer, 8);
            var view = new ReadOnlySpan<char>(buffer, length);
            return view.Length * 100000 + Sum(view); // 3 * 100000 + ((104*7+105)*7+33)
        }

        // GetPinnableReference of an empty span is a null reference.
        public static int EmptyPin()
        {
            Span<char> none = stackalloc char[0];
            fixed (char* p = none)
            {
                return p == null ? 1 : 2; // 1
            }
        }

        // CultureInfo.GetUserDefaultUICulture's shape (#232, swarm G1): the pinned span is a copy of a temporary that
        // holds either a stackalloc view or an array's, so the pin checks the owner at run time. A native view pins at
        // its address; an array-backed one would trap, since native code can't write into it.
        public static int CopiedCulturePin()
        {
            int length = flag + 2;
            Span<char> buffer = length <= 256 ? stackalloc char[length] : new char[length];
            fixed (char* p = buffer)
            {
                Fill(p, buffer.Length);
            }
            return buffer.ToString().Length * 1000 + buffer[0] * 3 + buffer[2]; // 3345
        }

        // An array-backed span (Stage 830's copy-pin): the writes through the pointer are copied back at the unpin.
        public static int ArrayBackedPin()
        {
            Span<char> managed = new char[4];
            int count;
            fixed (char* p = managed)
            {
                count = Fill(p, managed.Length);
            }
            return count * 1000 + managed[0] + managed[2] * 2;
        }

        // A span that is native here (stackalloc, pinned in place) and one that is array-backed (copied back).
        public static int MixedPin()
        {
            Span<char> buffer = flag > 0 ? stackalloc char[4] : new char[4];
            int count;
            fixed (char* p = buffer)
            {
                count = Fill(p, buffer.Length);
            }
            return count * 1000 + buffer[1];
        }

        public static int MixedArrayPin()
        {
            Span<char> buffer = flag > 5 ? stackalloc char[4] : new char[4];
            int count;
            fixed (char* p = buffer)
            {
                count = Fill(p, buffer.Length);
            }
            return count * 1000 + buffer[2];
        }
    }
}
