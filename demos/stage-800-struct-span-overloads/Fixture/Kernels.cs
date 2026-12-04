using System;
using SpanOverloads;

namespace StructSpanOverloads
{
    // The calls bind through MemberRefs to another assembly, as WinForms' ToolStrip.PaintInsertionMark calls
    // System.Drawing.Common's Graphics.DrawLines(Pen, ReadOnlySpan<Point>) (#232: a -5 ambiguity). The spans are default
    // values passed straight through, so only overload resolution is under test.
    public static class Kernels
    {
        private static void Draw(Canvas canvas, ReadOnlySpan<Point> points) => canvas.DrawLines("p", points);
        private static void DrawF(Canvas canvas, ReadOnlySpan<PointF> points) => canvas.DrawLines("p", points);

        public static int InstanceOverloads()
        {
            var canvas = new Canvas();
            Draw(canvas, default);
            int first = canvas.Last;
            DrawF(canvas, default);
            return first * 10 + canvas.Last;
        }

        private static int CountPoints(ReadOnlySpan<Point> points) => Canvas.Count(points);
        private static int CountPointFs(ReadOnlySpan<PointF> points) => Canvas.Count(points);

        public static int StaticOverloads() => CountPoints(default) + CountPointFs(default) * 100;
    }
}
