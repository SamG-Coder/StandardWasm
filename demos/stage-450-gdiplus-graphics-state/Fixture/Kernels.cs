using System;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 450 (lane D2 of #329, decision 0135): GDI+ startup, object lifetime, graphics state,
    // transforms, regions and clipping. Each kernel calls the flat API exactly as
    // System.Drawing.Common does. It returns a hash of the status codes and out values, and of
    // the pixels the kernel drew into a 32-bpp memory DC (no window). The browser host must
    // match Windows bit for bit.
    public static unsafe class Kernels
    {
        const int Ok = 0;

        public static long StartupAndShutdown()
        {
            IntPtr* slot = stackalloc IntPtr[1];
            int* input = stackalloc int[4];
            // Before startup, every entry reports GdiplusNotInitialized.
            long result = GdipCreateMatrix(slot);
            input[0] = 3; input[1] = 0; input[2] = 0; input[3] = 0;
            result = Mix(result, GdiplusStartup(slot, input, null));             // version 3 is accepted
            IntPtr third = slot[0];
            input[0] = 4;
            result = Mix(result, GdiplusStartup(slot, input, null));             // UnsupportedGdiplusVersion
            input[0] = 1; input[2] = 1;
            result = Mix(result, GdiplusStartup(slot, input, null));             // a hook request needs an output
            input[0] = 2; input[2] = 0;
            result = Mix(result, GdiplusStartup(slot, input, null));             // version 2 is accepted
            IntPtr second = slot[0];
            result = Mix(result, slot[0] != IntPtr.Zero ? 1 : 0);
            result = Mix(result, Start());
            result = Mix(result, GdipCreateMatrix(slot));
            result = Mix(result, GdipDeleteMatrix(slot[0]));
            Stop();
            GdiplusShutdown(second);
            GdiplusShutdown(third);
            result = Mix(result, GdipCreateMatrix(slot));                        // not initialized again
            return result;
        }

        public static long ObjectLifetime()
        {
            long result = Start();
            IntPtr* slot = stackalloc IntPtr[4];
            result = Mix(result, GdipCreateSolidFill(unchecked((int)0xff102030), null));
            result = Mix(result, GdipCreateSolidFill(unchecked((int)0xff102030), slot));
            result = Mix(result, GdipCreatePen1(unchecked((int)0xff000000), 1, 2, slot + 1));
            result = Mix(result, GdipCreatePen1(unchecked((int)0xff000000), 1, 1, slot + 2));  // UnitDisplay is invalid for pens
            result = Mix(result, GdipCreatePen2(slot[0], 2, 0, slot + 2));
            result = Mix(result, GdipCreatePath(0, slot + 3));
            result = Mix(result, GdipCreatePath(2, slot + 3));                  // fill mode out of range
            result = Mix(result, GdipDeleteBrush(IntPtr.Zero));
            result = Mix(result, GdipDeletePen(IntPtr.Zero));
            result = Mix(result, GdipDeleteBrush(slot[0]));
            result = Mix(result, GdipDeletePen(slot[1]));
            result = Mix(result, GdipDeletePen(slot[2]));
            result = Mix(result, GdipDeletePath(slot[3]));
            result = Mix(result, GdipCreateFromHDC(IntPtr.Zero, slot));
            result = Mix(result, GdipDeleteGraphics(IntPtr.Zero));
            Stop();
            return result;
        }

        public static long GraphicsModes()
        {
            long result = Start();
            IntPtr g = Open(4, 4, 0x808080);
            int* value = stackalloc int[1];
            for (int mode = -1; mode <= 4; mode++)
            {
                result = Mix(result, GdipSetSmoothingMode(g, mode));
                result = Mix(result, GdipGetSmoothingMode(g, value));
                result = Mix(result, *value);
            }
            for (int mode = -1; mode <= 5; mode++)
            {
                result = Mix(result, GdipSetPixelOffsetMode(g, mode));
                result = Mix(result, GdipGetPixelOffsetMode(g, value));
                result = Mix(result, *value);
            }
            for (int mode = -1; mode <= 8; mode++)
            {
                result = Mix(result, GdipSetInterpolationMode(g, mode));
                result = Mix(result, GdipGetInterpolationMode(g, value));
                result = Mix(result, *value);
            }
            for (int mode = -1; mode <= 6; mode++)
            {
                result = Mix(result, GdipSetTextRenderingHint(g, mode));
                result = Mix(result, GdipGetTextRenderingHint(g, value));
                result = Mix(result, *value);
            }
            for (int unit = -1; unit <= 7; unit++)
            {
                result = Mix(result, GdipSetPageUnit(g, unit));
                result = Mix(result, GdipGetPageUnit(g, value));
                result = Mix(result, *value);
            }
            float* dpi = stackalloc float[1];
            result = Mix(result, GdipGetDpiY(g, dpi));
            result = Mix(result, Bits(*dpi));
            *value = 0x12345678;
            result = Mix(result, GdipGetNearestColor(g, value));
            result = Mix(result, *value);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long MatricesAndTransforms()
        {
            long result = Start();
            IntPtr g = Open(4, 4, 0x808080);
            IntPtr* slot = stackalloc IntPtr[2];
            float* elements = stackalloc float[6];
            int* equal = stackalloc int[1];
            GdipCreateMatrix(slot);
            GdipCreateMatrix(slot + 1);
            result = Mix(result, GdipTranslateMatrix(slot[0], 1.5f, -2, 0));
            result = Mix(result, GdipTranslateMatrix(slot[0], 3, 4, 1));
            result = Mix(result, GdipTranslateMatrix(slot[0], 3, 4, 2));          // invalid order
            result = Mix(result, GdipIsMatrixEqual(slot[0], slot[1], equal));
            result = Mix(result, *equal);
            result = Mix(result, GdipTranslateWorldTransform(g, 2, 3, 0));
            result = Mix(result, GdipScaleWorldTransform(g, 2, 0.5f, 0));
            result = Mix(result, GdipTranslateWorldTransform(g, 1, 1, 1));
            result = Mix(result, GdipGetWorldTransform(g, slot[1]));
            result = Mix(result, GdipGetMatrixElements(slot[1], elements));
            for (int i = 0; i < 6; i++) result = Mix(result, Bits(elements[i]));
            result = Mix(result, GdipGetMatrixElements(slot[0], elements));
            for (int i = 0; i < 6; i++) result = Mix(result, Bits(elements[i]));
            result = Mix(result, GdipIsMatrixEqual(slot[1], slot[1], equal));
            result = Mix(result, *equal);
            GdipDeleteMatrix(slot[0]);
            GdipDeleteMatrix(slot[1]);
            GdipDeleteGraphics(g);
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long SaveRestore()
        {
            long result = Start();
            IntPtr g = Open(10, 6, 0x808080);
            IntPtr* brush = stackalloc IntPtr[1];
            int* states = stackalloc int[3];
            int* value = stackalloc int[1];
            GdipCreateSolidFill(unchecked((int)0xffff0000), brush);
            result = Mix(result, GdipSaveGraphics(g, states));
            GdipTranslateWorldTransform(g, 3, 1, 0);
            GdipSetSmoothingMode(g, 4);
            GdipSetClipRect(g, 0, 0, 4, 3, 0);
            result = Mix(result, GdipSaveGraphics(g, states + 1));
            GdipSetPageUnit(g, 3);
            result = Mix(result, GdipSaveGraphics(g, states + 2));
            result = Mix(result, GdipRestoreGraphics(g, states[1]));             // also drops states[2]
            result = Mix(result, GdipGetPageUnit(g, value));
            result = Mix(result, *value);
            result = Mix(result, GdipGetSmoothingMode(g, value));
            result = Mix(result, *value);
            result = Mix(result, GdipFillRectangle(g, brush[0], 0, 0, 10, 10));   // translated and clipped
            result = Mix(result, GdipRestoreGraphics(g, states[2]));             // already gone: ignored
            result = Mix(result, GdipRestoreGraphics(g, states[0]));
            result = Mix(result, GdipGetSmoothingMode(g, value));
            result = Mix(result, *value);
            GdipSetSolidFillColor(brush[0], unchecked((int)0xff0000ff));
            result = Mix(result, GdipFillRectangle(g, brush[0], 0, 4, 2, 2));
            result = Mix(result, GdipRestoreGraphics(g, 12345));
            GdipDeleteBrush(brush[0]);
            GdipDeleteGraphics(g);
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long DeviceContextHandoff()
        {
            long result = Start();
            IntPtr dc = Canvas.Open(8, 4);
            IntPtr* slot = stackalloc IntPtr[3];
            // The DC's viewport origin and clip at creation apply; later changes don't.
            Gdi.SetViewportOrgEx(dc, 1, 0, null);
            Gdi.IntersectClipRect(dc, 0, 0, 6, 3);
            result = Mix(result, GdipCreateFromHDC(dc, slot));
            Gdi.SetViewportOrgEx(dc, 0, 1, null);
            Gdi.IntersectClipRect(dc, 0, 0, 2, 2);
            GdipCreateSolidFill(unchecked((int)0xff20c040), slot + 1);
            result = Mix(result, GdipFillRectangle(slot[0], slot[1], 0, 0, 20, 20));
            result = Mix(result, GdipGetDC(slot[0], slot + 2));
            result = Mix(result, slot[2] == dc ? 1 : 0);
            // While the DC is out, the Graphics is busy.
            result = Mix(result, GdipFillRectangle(slot[0], slot[1], 0, 0, 1, 1));
            result = Mix(result, GdipGetDC(slot[0], slot + 2));
            result = Mix(result, GdipReleaseDC(slot[0], slot[2]));
            result = Mix(result, GdipReleaseDC(slot[0], slot[2]));
            GdipDeleteBrush(slot[1]);
            result = Mix(result, GdipDeleteGraphics(slot[0]));
            Stop();
            return Mix(result, Canvas.Close());
        }

        static long Bounds(IntPtr region, IntPtr g, long result)
        {
            float* rect = stackalloc float[4];
            int* flag = stackalloc int[1];
            result = Mix(result, GdipGetRegionBounds(region, g, rect));
            for (int i = 0; i < 4; i++) result = Mix(result, Bits(rect[i]));
            result = Mix(result, GdipIsEmptyRegion(region, g, flag));
            result = Mix(result, *flag);
            result = Mix(result, GdipIsInfiniteRegion(region, g, flag));
            return Mix(result, *flag);
        }

        public static long Regions()
        {
            long result = Start();
            IntPtr g = Open(4, 4, 0x808080);
            IntPtr* slot = stackalloc IntPtr[3];
            float* rect = stackalloc float[4];
            result = Mix(result, GdipCreateRegion(slot));
            result = Bounds(slot[0], g, result);
            rect[0] = 1; rect[1] = 2; rect[2] = 10; rect[3] = 5;
            result = Mix(result, GdipCombineRegionRect(slot[0], rect, 1));       // infinite AND rect
            result = Bounds(slot[0], g, result);
            for (int mode = 0; mode <= 6; mode++)
            {
                result = Mix(result, GdipCloneRegion(slot[0], slot + 1));
                rect[0] = 6; rect[1] = -1; rect[2] = 8.5f; rect[3] = 4;
                result = Mix(result, GdipCombineRegionRect(slot[1], rect, mode));
                result = Bounds(slot[1], g, result);
                GdipDeleteRegion(slot[1]);
            }
            rect[0] = 3; rect[1] = 3; rect[2] = -2; rect[3] = -2;               // negative extent
            result = Mix(result, GdipCreateRegionRect(rect, slot + 1));
            result = Bounds(slot[1], g, result);
            result = Mix(result, GdipCombineRegionRegion(slot[0], slot[1], 3));
            result = Bounds(slot[0], g, result);
            result = Mix(result, GdipTranslateRegion(slot[0], 0.5f, -1));
            result = Bounds(slot[0], g, result);
            rect[0] = 0; rect[1] = 0; rect[2] = 0; rect[3] = 0;
            result = Mix(result, GdipCreateRegionRect(rect, slot + 2));
            result = Bounds(slot[2], g, result);
            GdipDeleteRegion(slot[0]);
            GdipDeleteRegion(slot[1]);
            GdipDeleteRegion(slot[2]);
            GdipDeleteGraphics(g);
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long RegionHandles()
        {
            long result = Start();
            IntPtr g = Open(4, 4, 0x808080);
            IntPtr* slot = stackalloc IntPtr[2];
            float* rect = stackalloc float[4];
            Rect box;
            result = Mix(result, GdipCreateRegion(slot));
            result = Mix(result, GdipGetRegionHRgn(slot[0], g, slot + 1));
            result = Mix(result, slot[1] == IntPtr.Zero ? 1 : 0);                // infinite: NULL
            rect[0] = 1.25f; rect[1] = 2; rect[2] = 5.5f; rect[3] = 3;
            GdipCombineRegionRect(slot[0], rect, 0);
            rect[0] = 4; rect[1] = 0; rect[2] = 2; rect[3] = 8;
            GdipCombineRegionRect(slot[0], rect, 2);
            result = Mix(result, GdipGetRegionHRgn(slot[0], g, slot + 1));
            result = Mix(result, Gdi.GetRgnBox(slot[1], &box));
            result = Mix(result, Mix(Mix(Mix(box.Left, box.Top), box.Right), box.Bottom));
            Gdi.DeleteObject(slot[1]);
            GdipTranslateWorldTransform(g, 10, 20, 0);
            result = Mix(result, GdipGetRegionHRgn(slot[0], g, slot + 1));
            result = Mix(result, Gdi.GetRgnBox(slot[1], &box));
            result = Mix(result, Mix(Mix(Mix(box.Left, box.Top), box.Right), box.Bottom));
            Gdi.DeleteObject(slot[1]);
            GdipDeleteRegion(slot[0]);
            GdipDeleteGraphics(g);
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long ClipRectangles()
        {
            long result = Start();
            IntPtr g = Open(16, 10, 0x808080);
            IntPtr* slot = stackalloc IntPtr[2];
            float* rect = stackalloc float[4];
            GdipCreateSolidFill(unchecked((int)0xff3060c0), slot);
            result = Mix(result, GdipSetClipRect(g, 1, 1, 10, 6, 0));
            result = Mix(result, GdipSetClipRect(g, 4, 0, 4, 20, 4));           // exclude a column
            result = Mix(result, GdipSetClipRect(g, 9.5f, 5.5f, 4, 4, 2));      // union a fractional square
            result = Mix(result, GdipSetClipRect(g, 0, 0, 1, 1, 7));            // invalid mode
            result = Mix(result, GdipFillRectangle(g, slot[0], 0, 0, 16, 10));
            result = Mix(result, GdipCreateRegion(slot + 1));
            result = Mix(result, GdipGetClip(g, slot[1]));
            result = Bounds(slot[1], g, result);
            GdipTranslateWorldTransform(g, 2, 1, 0);
            result = Mix(result, GdipGetClip(g, slot[1]));                       // in world coordinates
            result = Bounds(slot[1], g, result);
            result = Mix(result, GdipTranslateClip(g, 3, 2));
            GdipSetSolidFillColor(slot[0], unchecked((int)0xffe0e000));
            result = Mix(result, GdipFillRectangle(g, slot[0], -2, -1, 16, 10));
            rect[0] = 0; rect[1] = 0; rect[2] = 3; rect[3] = 3;
            GdipCombineRegionRect(slot[1], rect, 0);
            result = Mix(result, GdipSetClipRegion(g, slot[1], 0));             // world (0,0) is device (2,1)
            GdipSetSolidFillColor(slot[0], unchecked((int)0xff000000));
            result = Mix(result, GdipFillRectangle(g, slot[0], -2, -1, 16, 10));
            GdipDeleteRegion(slot[1]);
            GdipDeleteBrush(slot[0]);
            GdipDeleteGraphics(g);
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long ClearAndPageUnits()
        {
            long result = Start();
            IntPtr g = Open(20, 12, 0x808080);
            IntPtr* slot = stackalloc IntPtr[1];
            result = Mix(result, GdipGraphicsClear(g, unchecked((int)0xff336699)));
            GdipSetClipRect(g, 2, 2, 6, 4, 0);
            result = Mix(result, GdipGraphicsClear(g, 0x40336699));               // copies premultiplied color
            GdipSetClipRect(g, 10, 2, 3, 3, 0);
            result = Mix(result, GdipGraphicsClear(g, 0));
            GdipSetClipRect(g, 0, 0, 100, 100, 0);
            GdipCreateSolidFill(unchecked((int)0xffc04020), slot);
            GdipSetPageUnit(g, 3);                                              // points: 96/72 pixels each
            result = Mix(result, GdipFillRectangle(g, slot[0], 3, 6, 3, 2.25f));
            GdipSetPageUnit(g, 6);                                              // millimeters
            result = Mix(result, GdipFillRectangle(g, slot[0], 3, 1, 1.5f, 0.5f));
            GdipSetPageUnit(g, 4);
            result = Mix(result, GdipFillRectangle(g, slot[0], 0.15f, 0.08f, 0.02f, 0.03f));
            GdipDeleteBrush(slot[0]);
            GdipDeleteGraphics(g);
            Stop();
            return Mix(result, Canvas.Close());
        }
    }
}
