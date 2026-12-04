using System;
using System.Runtime.InteropServices;

namespace GenericPins
{
    // Generic methods that pin a `!!0&` (`fixed (TChar* p = &MemoryMarshal.GetReference(value))`), as
    // CoreLib's Number.TryStringToNumber and Number.FormatFixed do for TChar = char or byte, and CsWin32's
    // SystemParametersInfo<T>(..., ref T) does for an integer T.
    public struct Metrics
    {
        public int Size, Width, Height;
        public short Weight;
    }

    public static unsafe class Pins
    {
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        private static extern void* Copy(void* destination, void* source, nuint count);

        // Read-only scan through the pinned first element of a span.
        public static int CountDigits<TChar>(ReadOnlySpan<TChar> value) where TChar : unmanaged
        {
            fixed (TChar* start = &MemoryMarshal.GetReference(value))
            {
                int count = 0;
                for (int i = 0; i < value.Length; i++)
                {
                    int unit = sizeof(TChar) == 1 ? ((byte*)start)[i] : ((char*)start)[i];
                    if (unit >= '0' && unit <= '9') count++;
                }
                return count;
            }
        }

        // A generic `ref T` lent to one P/Invoke.
        public static void CopyInto<T>(ref T target, T* source) where T : unmanaged
        {
            fixed (T* pointer = &target) Copy(pointer, source, (nuint)sizeof(T));
        }

        // Writes through the pinned character: the read-only lowering must not apply.
        public static int Overwrite<TChar>(Span<TChar> value) where TChar : unmanaged
        {
            fixed (TChar* start = &MemoryMarshal.GetReference(value))
            {
                ((char*)start)[0] = 'Z';
                return value.Length;
            }
        }
    }

    public static unsafe class Kernels
    {
        public static int CharDigits() => Pins.CountDigits<char>("a1b22c333".AsSpan());

        public static int EmptyCharSpan() => Pins.CountDigits<char>(ReadOnlySpan<char>.Empty) + 7;

        // The same scan with TChar = byte: Stage 807 lowers GetReference<TChar> closed to byte as a byte-span pin.
        public static int ByteDigits()
        {
            byte[] text = { (byte)'4', (byte)'x', (byte)'2', (byte)'9' };
            return Pins.CountDigits<byte>(text);
        }

        public static int GenericIntLocal()
        {
            int target = 5, source = 1234567;
            Pins.CopyInto(ref target, &source);
            return target;
        }

        // A struct argument, as SystemParametersInfo<NONCLIENTMETRICSW>(action, ref metrics) pins its T.
        public static int GenericStructLocal()
        {
            var target = new Metrics { Size = 1, Width = 2, Height = 3, Weight = 4 };
            var source = new Metrics { Size = 24, Width = 640, Height = 480, Weight = 700 };
            Pins.CopyInto(ref target, &source);
            return target.Size + target.Width * 10 + target.Height * 1000 + target.Weight * 7;
        }

        public static int GenericLongElement()
        {
            var values = new long[] { 1, 2, 3 };
            long source = 0x0000000700000009;
            Pins.CopyInto(ref values[1], &source);
            return (int)(values[1] >> 32) * 100 + (int)values[1] + (int)values[0] * 1000 + (int)values[2] * 10000;
        }

        // The read-only character pin must not apply to a write through the pointer.
        public static int WriteThroughCharPin()
        {
            char[] buffer = { 'a', 'b', 'c' };
            int length = Pins.Overwrite<char>(buffer);
            return buffer[0] * 10 + length;
        }
    }
}
