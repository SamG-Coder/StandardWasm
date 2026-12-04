using System;
using System.Threading;

namespace NativeWordFieldAddresses
{
    // The shape of CoreLib's UnmanagedMemoryStream: a nuint length read and written through Volatile, beside a long
    // position, as ReadCore does with `(long)Volatile.Read(ref _length) - position`.
    public sealed class Window
    {
        private nuint _length;
        private long _position;
        private nint _offset;

        public Window(nuint length, long position, nint offset)
        {
            _length = length;
            _position = position;
            _offset = offset;
        }

        public long Remaining() => (long)Volatile.Read(ref _length) - _position;

        public void Extend(nuint by) => Volatile.Write(ref _length, Volatile.Read(ref _length) + by);

        public nint Offset() => Volatile.Read(ref _offset);

        public void Advance(nuint by) => Add(ref _length, by);

        public nuint Length => _length;

        private static void Add(ref nuint location, nuint value) => location += value;
    }

    public static class Kernels
    {
        public static int VolatileRead() => (int)new Window(40, 3, 0).Remaining();

        public static int VolatileWrite()
        {
            var window = new Window(40, 3, 0);
            window.Extend(2);
            return (int)window.Remaining() * 100 + (int)window.Length;
        }

        // The nint field took this path already; it stays beside its unsigned twin.
        public static int SignedNeighbour() => (int)new Window(1, 0, -5).Offset();

        public static int RefArgument()
        {
            var window = new Window(7, 0, 0);
            window.Advance(5);
            window.Advance(nuint.MaxValue); // wraps: 12 - 1
            return (int)window.Length;
        }

        public static int NullWindow()
        {
            Window window = null;
            try { return (int)window.Remaining(); }
            catch (NullReferenceException) { return -1; }
        }
    }
}
