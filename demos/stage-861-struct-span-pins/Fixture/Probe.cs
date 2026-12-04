using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace StructSpanPins
{
    // System.Drawing's Graphics.DrawLines(Pen, Point[]) and FillRectangles(Brush, Rectangle[]) (#232, decision 0222 amendment):
    // the array overload passes points.AsSpan(), a Span<T>, as a ReadOnlySpan<T>, and the span overload pins it
    // (`fixed (Point* p = points)`) for GDI+, which only reads the elements. Here the pinned elements are read in place, the other
    // read-only use the proof accepts; GDI+'s own inputs are on NativeInputPins' allowlist.
    public struct Pt
    {
        public int X, Y;
        public Pt(int x, int y) { X = x; Y = y; }
    }

    public struct Box
    {
        public int X, Y, Width, Height;
        public Box(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; }
    }

    public static unsafe class Probe
    {
        // The span overload: the pin, then whole elements read through the pointer.
        private static int DrawLines(ReadOnlySpan<Pt> points)
        {
            fixed (Pt* p = points)
            {
                int total = points.Length == 0 ? -7 : points.Length;
                for (int i = 0; i < points.Length; i++)
                {
                    Pt point = p[i];
                    total = unchecked(total * 31 + point.X * 7 + point.Y);
                }
                return total;
            }
        }

        private static int FillRectangles(ReadOnlySpan<Box> rects)
        {
            fixed (Box* p = rects)
            {
                int total = 0;
                for (int i = 0; i < rects.Length; i++)
                {
                    Box box = p[i];
                    total = unchecked(total * 31 + box.X + box.Y * 2 + box.Width * 3 + box.Height * 5);
                }
                return total;
            }
        }

        // The array overloads: T[] -> AsSpan() -> ReadOnlySpan<T>.
        private static int DrawLines(Pt[] points) => DrawLines(points.AsSpan());

        private static int FillRectangles(Box[] rects) => FillRectangles(rects.AsSpan());

        // Elements written before the call are what the pin sees, including a default element, and an empty array pins to null.
        public static int PointArrays()
        {
            Pt[] points = { new Pt(1, 2), new Pt(3, 4), default, new Pt(-5, 6) };
            points[1].Y = 40;
            return DrawLines(points) % 1000000 * 10 + (DrawLines(new Pt[0]) == -7 ? 1 : 0);
        }

        public static int RectangleArrays()
        {
            Box[] rects = { new Box(1, 2, 3, 4), new Box(5, 6, 7, 8) };
            int before = FillRectangles(rects);
            rects[0] = new Box(9, 10, 11, 12);
            return unchecked(before * 1000 + FillRectangles(rects) % 1000);
        }

        // A view over part of the array: start and length scale by sizeof(T).
        public static int PartialView()
        {
            Pt[] points = { new Pt(1, 1), new Pt(2, 2), new Pt(3, 3), new Pt(4, 4) };
            return DrawLines(points.AsSpan(1, 2));
        }

        // Decision 0222's byte owner: ReadOnlySpan<Pt> over a byte[] (SpanReader's shape), pinned through the same overload; the pin
        // copies the bytes.
        private static ReadOnlySpan<Pt> AsPoints(ReadOnlySpan<byte> bytes, int count) =>
            MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<byte, Pt>(ref MemoryMarshal.GetReference(bytes)), count);

        public static int ByteView()
        {
            byte[] bytes = new byte[24];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * 3 + 1);
            return DrawLines(AsPoints(bytes, 3));
        }

        // Element reads of the read-only view itself (decision 0222's get_Item + ldobj/ldfld) over the cells.
        private static int Sum(ReadOnlySpan<Pt> points)
        {
            int total = 0;
            for (int i = 0; i < points.Length; i++) total += points[i].X * 10 + points[i].Y;
            return total;
        }

        public static int ElementReads()
        {
            Pt[] points = { new Pt(1, 2), new Pt(3, 4), default };
            return Sum(points.AsSpan()) * 100 + Sum(points.AsSpan(1, 2));
        }
    }
}
