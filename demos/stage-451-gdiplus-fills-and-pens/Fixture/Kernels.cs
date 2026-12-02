using System;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 451 (lane D2 of #329, decision 0135): GDI+ fills, pens, paths, gradients and
    // antialiasing, drawn into 32-bpp memory DCs only (no window). Exact kernels mix the
    // GetDIBits pixel hash into their result. The kernels named in verify.mjs's tolerances return
    // only their status hash; the runner compares their pixels within decision 0135's measured
    // tolerance.
    public static unsafe class Kernels
    {
        const int Background = 0x406080;

        static IntPtr Solid(int argb)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateSolidFill(argb, slot);
            return slot[0];
        }

        static IntPtr Pen(int argb, float width, int unit)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreatePen1(argb, width, unit, slot);
            return slot[0];
        }

        static long Finish(IntPtr g, long result)
        {
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long FillRectangles()
        {
            long result = Start();
            IntPtr g = Open(24, 16, Background);
            IntPtr opaque = Solid(unchecked((int)0xff336699)), half = Solid(unchecked((int)0x80ff2000));
            result = Mix(result, GdipFillRectangle(g, opaque, 1, 1, 6, 4));
            result = Mix(result, GdipFillRectangle(g, opaque, 8.5f, 1.25f, 5.5f, 3.5f));
            result = Mix(result, GdipFillRectangle(g, opaque, 15.3f, 1.7f, 5.4f, 3.3f));
            result = Mix(result, GdipFillRectangle(g, opaque, 22, 1, -3, 3));        // negative width: nothing
            result = Mix(result, GdipFillRectangle(g, half, 2, 3, 8, 5));            // translucent blend
            result = Mix(result, GdipFillRectangle(g, Solid(0x00ffffff), 0, 0, 24, 16)); // fully transparent
            int* rects = stackalloc int[8];
            rects[0] = 1; rects[1] = 9; rects[2] = 3; rects[3] = 3;
            rects[4] = 6; rects[5] = 10; rects[6] = 4; rects[7] = 5;
            result = Mix(result, GdipFillRectanglesI(g, half, rects, 2));
            result = Mix(result, GdipFillRectanglesI(g, half, rects, 0));
            GdipTranslateWorldTransform(g, 12.5f, 8, 0);
            GdipScaleWorldTransform(g, 1.5f, 1, 0);
            result = Mix(result, GdipFillRectangle(g, opaque, 0, 0, 4, 3));
            GdipSetPixelOffsetMode(g, 4);
            result = Mix(result, GdipFillRectangle(g, half, 2, 4, 3, 3));
            return Finish(g, result);
        }

        public static long FillPolygons()
        {
            long result = Start();
            IntPtr g = Open(32, 16, Background);
            IntPtr brush = Solid(unchecked((int)0xffe0c020)), half = Solid(0x6020ff40);
            int* p = stackalloc int[10];
            p[0] = 1; p[1] = 1; p[2] = 8; p[3] = 3; p[4] = 3; p[5] = 7;
            result = Mix(result, GdipFillPolygonI(g, brush, p, 3, 0));
            // A five-pointed star: alternate leaves the center empty, winding fills it.
            p[0] = 16; p[1] = 1; p[2] = 19; p[3] = 14; p[4] = 10; p[5] = 5; p[6] = 22; p[7] = 5; p[8] = 13; p[9] = 14;
            result = Mix(result, GdipFillPolygonI(g, brush, p, 5, 0));
            GdipTranslateWorldTransform(g, 9, 0, 0);
            result = Mix(result, GdipFillPolygonI(g, half, p, 5, 1));
            GdipTranslateWorldTransform(g, -25, 8, 0);
            p[0] = 1; p[1] = 1; p[2] = 6; p[3] = 1; p[4] = 6; p[5] = 6; p[6] = 1; p[7] = 6;   // a rectangle
            result = Mix(result, GdipFillPolygonI(g, brush, p, 4, 0));
            result = Mix(result, GdipFillPolygonI(g, brush, p, 2, 0));
            return Finish(g, result);
        }

        public static long ThinLines()
        {
            long result = Start();
            IntPtr g = Open(40, 24, Background);
            IntPtr pen = Pen(unchecked((int)0xff000000), 1, 2);
            // Every octant from a center, then half-way ties in each direction.
            float cx = 10, cy = 10;
            float* ends = stackalloc float[16];
            ends[0] = 19; ends[1] = 14; ends[2] = 14; ends[3] = 19; ends[4] = 6; ends[5] = 19; ends[6] = 1; ends[7] = 14;
            ends[8] = 1; ends[9] = 6; ends[10] = 6; ends[11] = 1; ends[12] = 14; ends[13] = 1; ends[14] = 19; ends[15] = 6;
            for (int i = 0; i < 8; i++) result = Mix(result, GdipDrawLine(g, pen, cx, cy, ends[2 * i], ends[2 * i + 1]));
            GdipSetPenColor(pen, unchecked((int)0xffffffff));
            result = Mix(result, GdipDrawLine(g, pen, 22, 1, 24, 2));
            result = Mix(result, GdipDrawLine(g, pen, 28, 2, 26, 1));
            result = Mix(result, GdipDrawLine(g, pen, 22, 5, 24, 4));
            result = Mix(result, GdipDrawLine(g, pen, 26, 4, 27, 6));
            result = Mix(result, GdipDrawLine(g, pen, 29, 4, 28, 6));
            result = Mix(result, GdipDrawLine(g, pen, 22.5f, 8.5f, 30.5f, 12.5f));
            result = Mix(result, GdipDrawLine(g, pen, 22.3f, 14.6f, 34.2f, 16.1f));
            result = Mix(result, GdipDrawLine(g, pen, 33, 3, 33, 3));               // zero length: nothing
            result = Mix(result, GdipDrawLine(g, pen, 38, 1, 38, 10));
            result = Mix(result, GdipDrawRectangle(g, pen, 31.5f, 17.5f, 5, 4));
            result = Mix(result, GdipDrawRectangle(g, pen, 2, 21, 6, 0));
            return Finish(g, result);
        }

        public static long Polylines()
        {
            long result = Start();
            IntPtr g = Open(24, 16, Background);
            IntPtr pen = Pen(unchecked((int)0x80ffff00), 1, 2);
            int* p = stackalloc int[10];
            p[0] = 1; p[1] = 1; p[2] = 10; p[3] = 1; p[4] = 10; p[5] = 8; p[6] = 2; p[7] = 12; p[8] = 1; p[9] = 1;
            result = Mix(result, GdipDrawLinesI(g, pen, p, 5));                     // translucent joins
            result = Mix(result, GdipDrawLinesI(g, pen, p, 1));
            IntPtr brush = Solid(unchecked((int)0xff20e0e0));
            IntPtr* slot = stackalloc IntPtr[1];
            result = Mix(result, GdipCreatePen2(brush, 1, 2, slot));
            GdipTranslateWorldTransform(g, 12, 2, 0);
            result = Mix(result, GdipDrawLinesI(g, slot[0], p, 4));
            result = Mix(result, GdipDrawRectangle(g, slot[0], 0, 0, 8, 6));
            GdipDeletePen(slot[0]);
            return Finish(g, result);
        }

        public static long WidePens()
        {
            long result = Start();
            IntPtr g = Open(40, 20, Background);
            IntPtr pen2 = Pen(unchecked((int)0xff000000), 2, 2), pen3 = Pen(unchecked((int)0xffffffff), 3, 2);
            result = Mix(result, GdipDrawRectangle(g, pen2, 2, 2, 5, 3));
            result = Mix(result, GdipDrawRectangle(g, pen3, 11, 2, 5, 3));
            result = Mix(result, GdipDrawRectangle(g, pen3, 20.5f, 2.5f, 6, 4));
            result = Mix(result, GdipDrawLine(g, pen3, 2, 12, 14, 12));
            result = Mix(result, GdipDrawLine(g, pen2, 18, 10, 18, 18));
            IntPtr world = Pen(unchecked((int)0xffff8000), 1, 0);
            GdipScaleWorldTransform(g, 3, 3, 0);
            result = Mix(result, GdipDrawRectangle(g, world, 8, 3, 3, 2));          // world unit pen: 3 pixels wide
            return Finish(g, result);
        }

        static IntPtr Gradient(float x, float y, float width, float height, int from, int to, int mode)
        {
            float* rect = stackalloc float[4];
            rect[0] = x; rect[1] = y; rect[2] = width; rect[3] = height;
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateLineBrushFromRect(rect, from, to, mode, 0, slot);
            return slot[0];
        }

        public static long LinearGradients()
        {
            long result = Start();
            IntPtr g = Open(32, 24, Background);
            result = Mix(result, GdipFillRectangle(g, Gradient(0, 0, 7, 1, unchecked((int)0xff000000), -1, 0), 0, 0, 32, 2));
            result = Mix(result, GdipFillRectangle(g, Gradient(0.5f, 0, 6, 1, unchecked((int)0xff102030), unchecked((int)0xfff0e0d0), 0), 0, 2, 32, 2));
            result = Mix(result, GdipFillRectangle(g, Gradient(0, 4, 1, 6, unchecked((int)0xffff0000), unchecked((int)0xff0000ff), 1), 0, 4, 6, 12));
            result = Mix(result, GdipFillRectangle(g, Gradient(6, 4, 8, 8, unchecked((int)0xff000000), -1, 2), 6, 4, 10, 10));
            result = Mix(result, GdipFillRectangle(g, Gradient(16, 4, 8, 6, unchecked((int)0xff000000), -1, 3), 16, 4, 10, 10));
            result = Mix(result, GdipFillRectangle(g, Gradient(0, 16, 9, 1, unchecked((int)0x80ff0000), unchecked((int)0xff0000ff), 0), 0, 16, 32, 3));
            result = Mix(result, GdipFillRectangle(g, Gradient(0, 19, 5, 1, 0, unchecked((int)0xff20ff20), 0), 0, 19, 32, 2));
            IntPtr moved = Gradient(0, 0, 10, 1, -1, unchecked((int)0xff000000), 0);
            result = Mix(result, GdipTranslateLineTransform(moved, 3, 0, 0));
            result = Mix(result, GdipFillRectangle(g, moved, 0, 21, 32, 3));
            float* rect = stackalloc float[4];
            IntPtr* slot = stackalloc IntPtr[1];
            rect[0] = 0; rect[1] = 0; rect[2] = 0; rect[3] = 5;
            result = Mix(result, GdipCreateLineBrushFromRect(rect, 0, -1, 0, 0, slot)); // degenerate rectangle
            rect[2] = 5;
            result = Mix(result, GdipCreateLineBrushFromRect(rect, 0, -1, 0, 4, slot)); // WrapModeClamp
            result = Mix(result, GdipCreateLineBrushFromRect(rect, 0, -1, 4, 0, slot)); // mode out of range
            Canvas.Close();
            GdipDeleteGraphics(g);
            Stop();
            return result;
        }

        static IntPtr Ellipse(float x, float y, float width, float height)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreatePath(0, slot);
            GdipAddPathArc(slot[0], x, y, width, height, 0, 360);
            GdipClosePathFigure(slot[0]);
            return slot[0];
        }

        public static long ArcPaths()
        {
            long result = Start();
            IntPtr g = Open(40, 24, Background);
            IntPtr brush = Solid(unchecked((int)0xffff8040)), pen = Pen(unchecked((int)0xff000000), 1, 2);
            IntPtr circle = Ellipse(1, 1, 10, 8);
            result = Mix(result, GdipFillPath(g, brush, circle));
            IntPtr* slot = stackalloc IntPtr[1];
            result = Mix(result, GdipCreatePath(1, slot));
            result = Mix(result, GdipAddPathArc(slot[0], 14, 1, 12, 12, 30, 120));
            result = Mix(result, GdipAddPathArc(slot[0], 16, 3, 8, 8, 150, -120));
            result = Mix(result, GdipClosePathFigure(slot[0]));
            result = Mix(result, GdipStartPathFigure(slot[0]));
            result = Mix(result, GdipAddPathArc(slot[0], 28, 2, 10, 6, -90, 270));
            result = Mix(result, GdipFillPath(g, brush, slot[0]));
            result = Mix(result, GdipAddPathArc(slot[0], 2, 12, 0, 4, 0, 90));         // empty ellipse: invalid
            result = Mix(result, GdipFillPath(g, brush, Ellipse(2, 13, 14, 9)));
            GdipDeletePath(slot[0]);
            GdipDeletePath(circle);
            return Finish(g, result);
        }

        // Thin strokes along flattened Beziers: GDI+'s own flattening decides which pixels a
        // curve's chords cross, so this kernel is compared within a tolerance.
        public static long ArcStrokes()
        {
            long result = Start();
            IntPtr g = Open(40, 24, Background);
            IntPtr pen = Pen(unchecked((int)0xff000000), 1, 2);
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreatePath(1, slot);
            GdipAddPathArc(slot[0], 14, 1, 12, 12, 30, 120);
            GdipAddPathArc(slot[0], 16, 3, 8, 8, 150, -120);
            GdipClosePathFigure(slot[0]);
            GdipStartPathFigure(slot[0]);
            GdipAddPathArc(slot[0], 28, 2, 10, 6, -90, 270);
            result = Mix(result, GdipDrawPath(g, pen, slot[0]));
            result = Mix(result, GdipDrawPath(g, pen, Ellipse(2, 13, 14, 9)));
            result = Mix(result, GdipDrawPath(g, pen, Ellipse(1, 1, 10, 8)));
            GdipDeletePath(slot[0]);
            Canvas.Close();
            GdipDeleteGraphics(g);
            Stop();
            return result;
        }

        public static long Antialiasing()
        {
            long result = Start();
            IntPtr g = Open(32, 16, Background);
            IntPtr brush = Solid(unchecked((int)0xffffffff)), half = Solid(unchecked((int)0x80000000));
            result = Mix(result, GdipSetSmoothingMode(g, 4));
            result = Mix(result, GdipFillRectangle(g, brush, 1, 1, 6, 4));
            result = Mix(result, GdipFillRectangle(g, brush, 9.3f, 1.1f, 5.5f, 4.2f));
            result = Mix(result, GdipFillRectangle(g, half, 16.6f, 0.4f, 6.3f, 5.8f));
            int* p = stackalloc int[6];
            p[0] = 1; p[1] = 7; p[2] = 14; p[3] = 10; p[4] = 4; p[5] = 15;
            result = Mix(result, GdipFillPolygonI(g, brush, p, 3, 0));
            return Finish(g, result);
        }

        public static long AntialiasedEllipse()
        {
            long result = Start();
            IntPtr g = Open(32, 16, Background);
            IntPtr brush = Solid(unchecked((int)0xffffffff));
            result = Mix(result, GdipSetSmoothingMode(g, 4));
            result = Mix(result, GdipFillPath(g, brush, Ellipse(1, 1, 12, 10)));
            result = Mix(result, GdipFillPath(g, brush, Ellipse(16.5f, 2.25f, 13, 11)));
            Canvas.Close();
            GdipDeleteGraphics(g);
            Stop();
            return result;
        }

        public static long AntialiasedStrokes()
        {
            long result = Start();
            IntPtr g = Open(32, 16, Background);
            IntPtr pen = Pen(unchecked((int)0xff000000), 1, 2), wide = Pen(unchecked((int)0xffffffff), 2.5f, 2);
            result = Mix(result, GdipSetSmoothingMode(g, 4));
            result = Mix(result, GdipDrawLine(g, pen, 15, 1, 30, 9));
            result = Mix(result, GdipDrawLine(g, wide, 2, 12, 28, 14));
            result = Mix(result, GdipDrawPath(g, pen, Ellipse(2, 2, 10, 8)));
            Canvas.Close();
            GdipDeleteGraphics(g);
            Stop();
            return result;
        }

        public static long PenDashes()
        {
            long result = Start();
            IntPtr pen = Pen(unchecked((int)0xff000000), 1, 2);
            int* count = stackalloc int[1];
            float* dashes = stackalloc float[3];
            dashes[0] = 2; dashes[1] = 1; dashes[2] = 3;
            result = Mix(result, GdipGetPenDashCount(pen, count));
            result = Mix(result, *count);
            for (int style = 0; style <= 6; style++)
            {
                result = Mix(result, GdipSetPenDashStyle(pen, style));
                result = Mix(result, GdipGetPenDashCount(pen, count));
                result = Mix(result, *count);
            }
            result = Mix(result, GdipSetPenDashArray(pen, dashes, 3));
            result = Mix(result, GdipGetPenDashCount(pen, count));
            result = Mix(result, *count);
            dashes[1] = 0;
            result = Mix(result, GdipSetPenDashArray(pen, dashes, 3));
            result = Mix(result, GdipSetPenDashArray(pen, dashes, 0));
            result = Mix(result, GdipSetPenDashOffset(pen, 1.5f));
            result = Mix(result, GdipSetPenMode(pen, 1));
            result = Mix(result, GdipSetPenMode(pen, 2));
            GdipDeletePen(pen);
            Stop();
            return result;
        }

        public static long DashedLine()
        {
            long result = Start();
            IntPtr g = Open(16, 4, Background);
            IntPtr pen = Pen(unchecked((int)0xff000000), 1, 2);
            GdipSetPenDashStyle(pen, 1);
            result = Mix(result, GdipDrawLine(g, pen, 0, 1, 15, 1));
            return Finish(g, result);
        }
    }
}
