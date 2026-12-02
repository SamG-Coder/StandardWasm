using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NativeBytePointers
{
    // The shape of CoreLib's Number.NumberBuffer: a ref struct whose Span<byte> digits come from
    // stackalloc, and whose DigitsPtr is Unsafe.AsPointer(ref MemoryMarshal.GetReference(Digits)).
    public unsafe ref struct DigitBuffer
    {
        public Span<byte> Digits;

        public DigitBuffer(byte* digits, int length) { Digits = new Span<byte>(digits, length); }

        public DigitBuffer(Span<byte> digits) { Digits = digits; }

        public byte* DigitsPtr => (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(Digits));
    }

    public static class Kernels
    {
        public static unsafe int PointerSpan()
        {
            byte* digits = stackalloc byte[8];
            digits[2] = 7;
            var buffer = new DigitBuffer(digits, 8);
            return buffer.DigitsPtr == digits ? buffer.DigitsPtr[2] : -1;
        }

        public static unsafe int StackallocSpan()
        {
            var buffer = new DigitBuffer(stackalloc byte[16]);
            byte* pointer = buffer.DigitsPtr;
            for (int i = 0; i < 16; i++) pointer[i] = (byte)(i * 3);
            int sum = 0;
            foreach (byte b in buffer.Digits) sum += b;
            return sum;
        }

        public static unsafe int OffsetSpan()
        {
            byte* digits = stackalloc byte[8];
            var buffer = new DigitBuffer(digits + 3, 5);
            *buffer.DigitsPtr = 42;
            return (int)(buffer.DigitsPtr - digits) * 100 + digits[3];
        }

        // An empty span over the null pointer: GetReference is a null reference, AsPointer null.
        public static unsafe int NullSpan()
        {
            var buffer = new DigitBuffer(null, 0);
            return buffer.DigitsPtr == null ? 1 : 0;
        }
    }
}
