using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System
{
    // System.Private.Windows.Core's System.SpanReader<T>, with its own namespace, reduced to what Icon.Initialize uses.
    public unsafe ref struct SpanReader<T> where T : unmanaged, IEquatable<T>
    {
        private ReadOnlySpan<T> _unread;

        public SpanReader(ReadOnlySpan<T> span) => _unread = span;

        public bool TryRead<TValue>(out TValue value) where TValue : unmanaged
        {
            if (sizeof(TValue) < sizeof(T) || sizeof(TValue) % sizeof(T) != 0) throw new ArgumentException("size");
            if (sizeof(TValue) > _unread.Length * sizeof(T))
            {
                value = default;
                return false;
            }
            value = Unsafe.ReadUnaligned<TValue>(ref Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(_unread)));
            UnsafeAdvance(sizeof(TValue) / sizeof(T));
            return true;
        }

        public bool TryRead<TValue>(int count, out ReadOnlySpan<TValue> value) where TValue : unmanaged
        {
            if (sizeof(TValue) < sizeof(T) || sizeof(TValue) % sizeof(T) != 0) throw new ArgumentException("size");
            if (sizeof(TValue) * count > _unread.Length * sizeof(T))
            {
                value = default;
                return false;
            }
            value = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<T, TValue>(ref MemoryMarshal.GetReference(_unread)), count);
            UnsafeAdvance(sizeof(TValue) / sizeof(T) * count);
            return true;
        }

        // The real SpanReader's advance, exactly: every caller passes 0 <= count <= _unread.Length.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void UnsafeAdvance(int count) => UncheckedSlice(ref _unread, count, _unread.Length - count);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void UncheckedSlice(ref ReadOnlySpan<T> span, int start, int length) =>
            span = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref MemoryMarshal.GetReference(span), (nint)(uint)start), length);
    }

}

namespace ByteStructSpans
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct ICONDIR { public ushort idReserved; public ushort idType; public ushort idCount; }

    public struct ICONDIRENTRY
    {
        public byte bWidth, bHeight, bColorCount, bReserved;
        public ushort wPlanes, wBitCount;
        public uint dwBytesInRes, dwImageOffset;
    }

    public static class Icons
    {
        // The entries as Icon.Initialize reads them, built in place: ReadOnlySpan<ICONDIRENTRY> over the bytes, then Length,
        // whole elements (get_Item + ldobj) and single fields (get_Item + ldfld).
        public static long Entries(byte[] data, int offset, int count, int extra = 0)
        {
            ReadOnlySpan<byte> bytes = data;
            bytes = bytes.Slice(offset);
            ReadOnlySpan<ICONDIRENTRY> entries =
                MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<byte, ICONDIRENTRY>(ref MemoryMarshal.GetReference(bytes)), count);
            long hash = entries.Length;
            for (int i = 0; i < entries.Length + extra; i++)
            {
                ICONDIRENTRY entry = entries[i];
                hash = hash * 31 + entry.bWidth + entry.bHeight * 3 + entry.bColorCount * 5 + entry.wBitCount * 7 +
                    entry.dwBytesInRes * 11 + entries[i].dwImageOffset * 13;
            }
            return hash;
        }

        // Two headers back to back: struct reads through SpanReader.TryRead<T>(out T), each followed by UnsafeAdvance.
        public static long Headers(byte[] data)
        {
            SpanReader<byte> reader = new(data);
            if (!reader.TryRead(out ICONDIR first)) return -1;
            if (!reader.TryRead(out ICONDIR second)) return -2 - first.idCount;
            if (reader.TryRead(out ICONDIR third)) return -3;
            return first.idReserved + first.idType * 10L + first.idCount * 100L +
                second.idReserved * 1000L + second.idType * 10000L + second.idCount * 100000L;
        }

        // Icon.Initialize's directory walk: the header, then idCount entries read in place.
        public static long Parse(byte[] data)
        {
            SpanReader<byte> reader = new(data);
            if (!reader.TryRead(out ICONDIR dir) || dir.idReserved != 0 || dir.idType != 1 || dir.idCount == 0) return -1;
            if (!reader.TryRead(dir.idCount, out ReadOnlySpan<ICONDIRENTRY> entries)) return -2;
            long hash = entries.Length;
            for (int i = 0; i < entries.Length; i++)
            {
                ICONDIRENTRY entry = entries[i];
                hash = hash * 31 + entry.bWidth + entry.bHeight * 3 + entry.bColorCount * 5 + entry.wBitCount * 7 +
                    entry.dwBytesInRes * 11 + entry.dwImageOffset * 13;
            }
            return hash;
        }
    }

    // Graphics.DrawLines' overload pair (ReadOnlySpan<Point> and ReadOnlySpan<PointF>), called through a MemberRef: both spans map to
    // the one StructByteSpan key, so binding must still tell them apart by element type.
    public static class Overloads<T>
    {
        public static int Count(ReadOnlySpan<ICONDIR> headers) => 1 + headers.Length * 10;
        public static int Count(ReadOnlySpan<ICONDIRENTRY> entries) => 2 + entries.Length * 10;
    }

    public static class Kernels
    {
        public static long SpanOverloads() =>
            Overloads<int>.Count(default(ReadOnlySpan<ICONDIR>)) * 100 + Overloads<int>.Count(default(ReadOnlySpan<ICONDIRENTRY>));

        private static byte[] Icon(int entries, int truncate = 0)
        {
            var data = new byte[6 + 16 * entries - truncate];
            data[2] = 1; data[4] = (byte)entries;
            for (int i = 0; i < entries; i++)
            {
                int at = 6 + 16 * i;
                if (at + 16 > data.Length) break;
                data[at] = (byte)(16 << i); data[at + 1] = (byte)(16 << i); data[at + 2] = (byte)(i == 0 ? 16 : 0);
                data[at + 6] = 32; data[at + 8] = (byte)(0x28 + i); data[at + 9] = (byte)i; data[at + 12] = (byte)(6 + 16 * entries + i);
            }
            return data;
        }

        // Two ICONDIRs (12 bytes); a third read finds too few bytes.
        public static long TwoHeaders() => Icons.Headers(new byte[] { 0, 0, 1, 0, 3, 0, 7, 0, 2, 0, 0xff, 0xff, 9 });

        public static long ShortData() => Icons.Headers(new byte[] { 0, 0, 1, 0, 3 });

        // Icon.Initialize's directory walk: TryRead(idCount, out ReadOnlySpan<ICONDIRENTRY>) through a span location (lane C3b,
        // decision 0231), then each entry read in place.
        public static long ParsedIcon() => Icons.Parse(Icon(3));

        // Too few bytes for the entries: TryRead's `value = default` path.
        public static long TruncatedIcon() => Icons.Parse(Icon(2, 4));

        public static long ThreeEntries() => Icons.Entries(Icon(3), 6, 3);

        public static long NoEntries() => Icons.Entries(Icon(1), 22, 0);

        // Reading past Length throws IndexOutOfRangeException, as on the CLR.
        public static long EntryPastEnd()
        {
            try { return Icons.Entries(Icon(2), 6, 2, extra: 1); }
            catch (IndexOutOfRangeException) { return -9; }
        }
    }
}
