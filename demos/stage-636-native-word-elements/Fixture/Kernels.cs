using System;
using System.Threading;

namespace NativeWordElements
{
    // Stage 636 (#329 lane C3b): managed addresses of IntPtr[] and UIntPtr[] elements. WinForms' ScreenDcCache keeps
    // screen DCs in a static IntPtr[] and takes and returns them with Interlocked on `ref s_items[i]` (ldelema IntPtr).
    public static class Kernels
    {
        static readonly IntPtr[] s_items = new IntPtr[4];

        // ScreenDcCache.Acquire's loop.
        static IntPtr Acquire()
        {
            for (int i = 0; i < s_items.Length; i++)
            {
                IntPtr item = Interlocked.Exchange(ref s_items[i], IntPtr.Zero);
                if (item != IntPtr.Zero) return item;
            }
            return (IntPtr)(-1);
        }

        // ScreenDcCache.Release's loop.
        static void Release(IntPtr value)
        {
            for (int i = 0; i < s_items.Length; i++)
                if (Interlocked.CompareExchange(ref s_items[i], value, IntPtr.Zero) == IntPtr.Zero) return;
        }

        static void Store(ref IntPtr target, int value) => target = (IntPtr)value;
        static void Put(ref UIntPtr target, UIntPtr value) => target = value;

        public static int CacheRoundTrip()
        {
            Array.Clear(s_items, 0, s_items.Length);
            Release((IntPtr)7);
            Release((IntPtr)9);
            int first = (int)Acquire(), second = (int)Acquire(), empty = (int)Acquire();
            return first * 100 + second * 10 + empty;
        }

        public static int CacheFull()
        {
            Array.Clear(s_items, 0, s_items.Length);
            for (int i = 1; i <= 5; i++) Release((IntPtr)i); // the fifth finds no free slot
            int sum = 0;
            for (int i = 0; i < s_items.Length; i++) sum = sum * 10 + (int)s_items[i];
            return sum;
        }

        public static int RefElementStore()
        {
            var words = new IntPtr[3];
            ref IntPtr middle = ref words[1];
            middle = (IntPtr)40;
            Store(ref words[2], -2);
            return (int)words[1] + (int)words[2];
        }

        public static int UnsignedElementStore()
        {
            var words = new UIntPtr[2];
            Put(ref words[0], UIntPtr.MaxValue);
            Put(ref words[1], UIntPtr.MaxValue);
            Put(ref words[1], UIntPtr.Zero);
            return (words[0] == UIntPtr.MaxValue ? 10 : 0) + (words[1] == UIntPtr.Zero ? 1 : 0);
        }

        public static int ElementOutOfRange()
        {
            var words = new IntPtr[2];
            try { Store(ref words[2], 1); return 0; }
            catch (IndexOutOfRangeException) { return 1; }
        }

        public static int NullArray()
        {
            IntPtr[] words = null;
            try { Store(ref words[0], 1); return 0; }
            catch (NullReferenceException) { return 1; }
        }
    }
}
