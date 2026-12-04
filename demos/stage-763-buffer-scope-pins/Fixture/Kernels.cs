using System;
using System.Runtime.InteropServices;

namespace BufferScopePins
{
    // CsWin32's PWSTR.
    public readonly unsafe struct PWSTR
    {
        internal readonly char* Value;
        internal PWSTR(char* value) => Value = value;
        public static implicit operator PWSTR(char* value) => new PWSTR(value);
    }

    // System.Private.Windows.Core's BufferScope<T>: a stack buffer that grows into a rented array.
    public ref struct BufferScope<T>
    {
        private T[] _array;
        private Span<T> _span;

        public BufferScope(Span<T> initialBuffer)
        {
            _array = null;
            _span = initialBuffer;
        }

        public void EnsureCapacity(int capacity, bool copy = false)
        {
            if (_span.Length >= capacity) return;
            // The real BufferScope rents from ArrayPool<T>.Shared; its event-source branch (SharedArrayPool.Rent IL 0x48) is
            // an instruction trap in trapping builds (decision 0221), so this fixture allocates the larger array instead.
            T[] newArray = new T[capacity];
            if (copy) _span.CopyTo(newArray);
            _array = newArray;
            _span = _array;
        }

        public ref T this[int i] => ref _span[i];
        public readonly Span<T> this[Range range] => _span[range];
        public ref T GetPinnableReference() => ref MemoryMarshal.GetReference(_span);
        public int Length => _span.Length;

        public void Dispose() => _array = null;
    }

    public static unsafe class Native
    {
        // memcpy stands in for user32!GetWindowTextW: native code writes the text through the PWSTR.
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        private static extern void* Copy(PWSTR destination, char* source, nuint bytes);

        internal static int GetText(PWSTR text, char* source, int length, int capacity)
        {
            int count = Math.Min(length, capacity - 1);
            Copy(text, source, (nuint)(count * 2));
            return count;
        }
    }

    public static unsafe class Window
    {
        // PInvokeCore.GetWindowText's shape: fixed (char* b = buffer) passes the buffer to native code, then the
        // managed code reads what it wrote.
        public static string GetWindowText(char* source, int textLength)
        {
            int bufferSize = 0;
            using BufferScope<char> buffer = new(stackalloc char[128]);
            while (true)
            {
                if (textLength == 0) return string.Empty;
                bufferSize = Math.Max(bufferSize, textLength);
                buffer.EnsureCapacity(bufferSize + 2);
                int result;
                fixed (char* b = buffer)
                {
                    result = Native.GetText(b, source, textLength, buffer.Length);
                }
                if (result == 0) return string.Empty;
                if (result > buffer.Length - 2)
                {
                    bufferSize = result;
                    continue;
                }
                return buffer[..result].ToString();
            }
        }
    }

    public static unsafe class Kernels
    {
        private static int Run(int length)
        {
            char* source = stackalloc char[length + 1];
            for (int i = 0; i < length; i++) source[i] = (char)('a' + i % 26);
            string text = Window.GetWindowText(source, length);
            int hash = text.Length;
            foreach (char c in text) hash = hash * 31 + c;
            return hash;
        }

        // A short title fits the stackalloc buffer: a native view, pinned at its own address.
        public static int StackBuffer() => Run(20);

        // A long title outgrows the stack buffer into an array: a managed view has no linear-memory address the native
        // code could write through, so the pin traps (the CLR returns the text).
        public static int TrapRentedBuffer() => Run(300);

        public static int EmptyTitle() => Run(0) + 7;
    }
}
