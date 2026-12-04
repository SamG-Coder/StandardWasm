using System;

namespace SpanOverloads
{
    // System.Drawing's shape: Point and PointF are both blittable 8-byte structs.
    public struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } }
    public struct PointF { public float X, Y; public PointF(float x, float y) { X = x; Y = y; } }

    // Graphics.DrawLines(Pen, ReadOnlySpan<Point>) and (Pen, ReadOnlySpan<PointF>): overloads that differ only in the
    // span's struct element. Each records which one ran.
    public sealed class Canvas
    {
        public int Last;
        public void DrawLines(string pen, ReadOnlySpan<Point> points) => Last = 1;
        public void DrawLines(string pen, ReadOnlySpan<PointF> points) => Last = 2;
        public static int Count(ReadOnlySpan<Point> points) => 10;
        public static int Count(ReadOnlySpan<PointF> points) => 20;
    }
}
