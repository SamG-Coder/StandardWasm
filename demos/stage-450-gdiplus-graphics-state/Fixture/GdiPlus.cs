using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    // The gdiplus.dll flat API as System.Drawing.Common's x86 interop declares it (lane D2 of
    // #329, decision 0135). Handles are opaque pointers. REAL is float. Out parameters are
    // pointers into stackalloc scratch, the pointer form the P/Invoke lowering admits.
    public static unsafe class Plus
    {
        [DllImport("gdiplus")] public static extern int GdiplusStartup(IntPtr* token, int* input, void* output);
        [DllImport("gdiplus")] public static extern void GdiplusShutdown(IntPtr token);

        [DllImport("gdiplus")] public static extern int GdipCreateFromHDC(IntPtr hdc, IntPtr* graphics);
        [DllImport("gdiplus")] public static extern int GdipDeleteGraphics(IntPtr graphics);
        [DllImport("gdiplus")] public static extern int GdipGetDC(IntPtr graphics, IntPtr* hdc);
        [DllImport("gdiplus")] public static extern int GdipReleaseDC(IntPtr graphics, IntPtr hdc);
        [DllImport("gdiplus")] public static extern int GdipSaveGraphics(IntPtr graphics, int* state);
        [DllImport("gdiplus")] public static extern int GdipRestoreGraphics(IntPtr graphics, int state);
        [DllImport("gdiplus")] public static extern int GdipGetWorldTransform(IntPtr graphics, IntPtr matrix);
        [DllImport("gdiplus")] public static extern int GdipTranslateWorldTransform(IntPtr graphics, float dx, float dy, int order);
        [DllImport("gdiplus")] public static extern int GdipScaleWorldTransform(IntPtr graphics, float sx, float sy, int order);
        [DllImport("gdiplus")] public static extern int GdipSetPageUnit(IntPtr graphics, int unit);
        [DllImport("gdiplus")] public static extern int GdipGetPageUnit(IntPtr graphics, int* unit);
        [DllImport("gdiplus")] public static extern int GdipSetSmoothingMode(IntPtr graphics, int mode);
        [DllImport("gdiplus")] public static extern int GdipGetSmoothingMode(IntPtr graphics, int* mode);
        [DllImport("gdiplus")] public static extern int GdipSetPixelOffsetMode(IntPtr graphics, int mode);
        [DllImport("gdiplus")] public static extern int GdipGetPixelOffsetMode(IntPtr graphics, int* mode);
        [DllImport("gdiplus")] public static extern int GdipSetInterpolationMode(IntPtr graphics, int mode);
        [DllImport("gdiplus")] public static extern int GdipGetInterpolationMode(IntPtr graphics, int* mode);
        [DllImport("gdiplus")] public static extern int GdipSetTextRenderingHint(IntPtr graphics, int mode);
        [DllImport("gdiplus")] public static extern int GdipGetTextRenderingHint(IntPtr graphics, int* mode);
        [DllImport("gdiplus")] public static extern int GdipGetDpiY(IntPtr graphics, float* dpi);
        [DllImport("gdiplus")] public static extern int GdipGetNearestColor(IntPtr graphics, int* argb);
        [DllImport("gdiplus")] public static extern int GdipGraphicsClear(IntPtr graphics, int argb);
        [DllImport("gdiplus")] public static extern int GdipSetClipRect(IntPtr graphics, float x, float y, float width, float height, int mode);
        [DllImport("gdiplus")] public static extern int GdipSetClipRegion(IntPtr graphics, IntPtr region, int mode);
        [DllImport("gdiplus")] public static extern int GdipGetClip(IntPtr graphics, IntPtr region);
        [DllImport("gdiplus")] public static extern int GdipTranslateClip(IntPtr graphics, float dx, float dy);

        [DllImport("gdiplus")] public static extern int GdipCreateMatrix(IntPtr* matrix);
        [DllImport("gdiplus")] public static extern int GdipDeleteMatrix(IntPtr matrix);
        [DllImport("gdiplus")] public static extern int GdipTranslateMatrix(IntPtr matrix, float dx, float dy, int order);
        [DllImport("gdiplus")] public static extern int GdipGetMatrixElements(IntPtr matrix, float* elements);
        [DllImport("gdiplus")] public static extern int GdipIsMatrixEqual(IntPtr first, IntPtr second, int* result);

        [DllImport("gdiplus")] public static extern int GdipCreateSolidFill(int argb, IntPtr* brush);
        [DllImport("gdiplus")] public static extern int GdipSetSolidFillColor(IntPtr brush, int argb);
        [DllImport("gdiplus")] public static extern int GdipCreateLineBrushFromRect(float* rect, int color1, int color2, int mode, int wrap, IntPtr* brush);
        [DllImport("gdiplus")] public static extern int GdipTranslateLineTransform(IntPtr brush, float dx, float dy, int order);
        [DllImport("gdiplus")] public static extern int GdipDeleteBrush(IntPtr brush);

        [DllImport("gdiplus")] public static extern int GdipCreatePen1(int argb, float width, int unit, IntPtr* pen);
        [DllImport("gdiplus")] public static extern int GdipCreatePen2(IntPtr brush, float width, int unit, IntPtr* pen);
        [DllImport("gdiplus")] public static extern int GdipDeletePen(IntPtr pen);
        [DllImport("gdiplus")] public static extern int GdipSetPenColor(IntPtr pen, int argb);
        [DllImport("gdiplus")] public static extern int GdipSetPenDashStyle(IntPtr pen, int style);
        [DllImport("gdiplus")] public static extern int GdipSetPenDashArray(IntPtr pen, float* dashes, int count);
        [DllImport("gdiplus")] public static extern int GdipSetPenDashOffset(IntPtr pen, float offset);
        [DllImport("gdiplus")] public static extern int GdipGetPenDashCount(IntPtr pen, int* count);
        [DllImport("gdiplus")] public static extern int GdipSetPenMode(IntPtr pen, int mode);

        [DllImport("gdiplus")] public static extern int GdipFillRectangle(IntPtr graphics, IntPtr brush, float x, float y, float width, float height);
        [DllImport("gdiplus")] public static extern int GdipFillRectanglesI(IntPtr graphics, IntPtr brush, int* rects, int count);
        [DllImport("gdiplus")] public static extern int GdipFillPolygonI(IntPtr graphics, IntPtr brush, int* points, int count, int fillMode);
        [DllImport("gdiplus")] public static extern int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);
        [DllImport("gdiplus")] public static extern int GdipDrawLine(IntPtr graphics, IntPtr pen, float x1, float y1, float x2, float y2);
        [DllImport("gdiplus")] public static extern int GdipDrawLinesI(IntPtr graphics, IntPtr pen, int* points, int count);
        [DllImport("gdiplus")] public static extern int GdipDrawRectangle(IntPtr graphics, IntPtr pen, float x, float y, float width, float height);
        [DllImport("gdiplus")] public static extern int GdipDrawPath(IntPtr graphics, IntPtr pen, IntPtr path);

        [DllImport("gdiplus")] public static extern int GdipCreatePath(int fillMode, IntPtr* path);
        [DllImport("gdiplus")] public static extern int GdipDeletePath(IntPtr path);
        [DllImport("gdiplus")] public static extern int GdipAddPathArc(IntPtr path, float x, float y, float width, float height, float start, float sweep);
        [DllImport("gdiplus")] public static extern int GdipStartPathFigure(IntPtr path);
        [DllImport("gdiplus")] public static extern int GdipClosePathFigure(IntPtr path);

        [DllImport("gdiplus")] public static extern int GdipCreateRegion(IntPtr* region);
        [DllImport("gdiplus")] public static extern int GdipCreateRegionRect(float* rect, IntPtr* region);
        [DllImport("gdiplus")] public static extern int GdipCloneRegion(IntPtr region, IntPtr* clone);
        [DllImport("gdiplus")] public static extern int GdipDeleteRegion(IntPtr region);
        [DllImport("gdiplus")] public static extern int GdipCombineRegionRect(IntPtr region, float* rect, int mode);
        [DllImport("gdiplus")] public static extern int GdipCombineRegionRegion(IntPtr region, IntPtr other, int mode);
        [DllImport("gdiplus")] public static extern int GdipTranslateRegion(IntPtr region, float dx, float dy);
        [DllImport("gdiplus")] public static extern int GdipIsEmptyRegion(IntPtr region, IntPtr graphics, int* result);
        [DllImport("gdiplus")] public static extern int GdipIsInfiniteRegion(IntPtr region, IntPtr graphics, int* result);
        [DllImport("gdiplus")] public static extern int GdipGetRegionBounds(IntPtr region, IntPtr graphics, float* rect);
        [DllImport("gdiplus")] public static extern int GdipGetRegionHRgn(IntPtr region, IntPtr graphics, IntPtr* hrgn);

        // Images (Stage 452).
        [DllImport("gdiplus")] public static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, byte* scan0, IntPtr* bitmap);
        [DllImport("gdiplus")] public static extern int GdipDisposeImage(IntPtr image);
        [DllImport("gdiplus")] public static extern int GdipCloneImage(IntPtr image, IntPtr* clone);
        [DllImport("gdiplus")] public static extern int GdipImageForceValidation(IntPtr image);
        [DllImport("gdiplus")] public static extern int GdipGetImageWidth(IntPtr image, int* width);
        [DllImport("gdiplus")] public static extern int GdipGetImageHeight(IntPtr image, int* height);
        [DllImport("gdiplus")] public static extern int GdipGetImagePixelFormat(IntPtr image, int* format);
        [DllImport("gdiplus")] public static extern int GdipGetImageType(IntPtr image, int* type);
        [DllImport("gdiplus")] public static extern int GdipGetImageFlags(IntPtr image, int* flags);
        [DllImport("gdiplus")] public static extern int GdipGetImageRawFormat(IntPtr image, byte* guid);
        [DllImport("gdiplus")] public static extern int GdipImageGetFrameDimensionsCount(IntPtr image, int* count);
        [DllImport("gdiplus")] public static extern int GdipImageGetFrameDimensionsList(IntPtr image, byte* guids, int count);
        [DllImport("gdiplus")] public static extern int GdipImageGetFrameCount(IntPtr image, byte* guid, int* count);
        [DllImport("gdiplus")] public static extern int GdipImageSelectActiveFrame(IntPtr image, byte* guid, int index);
        [DllImport("gdiplus")] public static extern int GdipBitmapGetPixel(IntPtr bitmap, int x, int y, int* argb);
        [DllImport("gdiplus")] public static extern int GdipBitmapSetPixel(IntPtr bitmap, int x, int y, int argb);
        [DllImport("gdiplus")] public static extern int GdipBitmapLockBits(IntPtr bitmap, int* rect, int flags, int format, int* data);
        [DllImport("gdiplus")] public static extern int GdipBitmapUnlockBits(IntPtr bitmap, int* data);
        [DllImport("gdiplus")] public static extern int GdipImageRotateFlip(IntPtr image, int type);
        [DllImport("gdiplus")] public static extern int GdipGetImageGraphicsContext(IntPtr image, IntPtr* graphics);
        [DllImport("gdiplus")] public static extern int GdipCreateBitmapFromHBITMAP(IntPtr hbitmap, IntPtr palette, IntPtr* bitmap);
        [DllImport("gdiplus")] public static extern int GdipCreateBitmapFromHICON(IntPtr icon, IntPtr* bitmap);
        [DllImport("gdiplus")] public static extern int GdipCreateHBITMAPFromBitmap(IntPtr bitmap, IntPtr* hbitmap, int background);
        [DllImport("gdiplus")] public static extern int GdipDrawImage(IntPtr graphics, IntPtr image, float x, float y);
        [DllImport("gdiplus")] public static extern int GdipDrawImageRect(IntPtr graphics, IntPtr image, float x, float y, float width, float height);
        [DllImport("gdiplus")] public static extern int GdipDrawImageRectRect(IntPtr graphics, IntPtr image, float dx, float dy, float dw, float dh,
            float sx, float sy, float sw, float sh, int unit, IntPtr attributes, IntPtr callback, IntPtr callbackData);

        // Image attributes, textures and property items (Stage 452, part 2).
        [DllImport("gdiplus")] public static extern int GdipCreateImageAttributes(IntPtr* attributes);
        [DllImport("gdiplus")] public static extern int GdipDisposeImageAttributes(IntPtr attributes);
        [DllImport("gdiplus")] public static extern int GdipSetImageAttributesColorMatrix(IntPtr attributes, int type, int enable, float* matrix, float* gray, int flags);
        [DllImport("gdiplus")] public static extern int GdipSetImageAttributesColorKeys(IntPtr attributes, int type, int enable, int low, int high);
        [DllImport("gdiplus")] public static extern int GdipSetImageAttributesRemapTable(IntPtr attributes, int type, int enable, int count, int* map);
        [DllImport("gdiplus")] public static extern int GdipSetImageAttributesWrapMode(IntPtr attributes, int wrap, int argb, int clamp);
        [DllImport("gdiplus")] public static extern int GdipCreateTexture(IntPtr image, int wrap, IntPtr* brush);
        [DllImport("gdiplus")] public static extern int GdipSetTextureTransform(IntPtr brush, IntPtr matrix);
        [DllImport("gdiplus")] public static extern int GdipGetTextureTransform(IntPtr brush, IntPtr matrix);
        [DllImport("gdiplus")] public static extern int GdipCreateMatrix2(float m11, float m12, float m21, float m22, float dx, float dy, IntPtr* matrix);
        [DllImport("gdiplus")] public static extern int GdipGetPropertyItemSize(IntPtr image, int id, int* size);
        [DllImport("gdiplus")] public static extern int GdipGetPropertyItem(IntPtr image, int id, int size, byte* item);

        static IntPtr token;

        // GdiplusStartupInput { GdiplusVersion = 1, DebugEventCallback = null,
        // SuppressBackgroundThread = FALSE, SuppressExternalCodecs = FALSE }.
        public static int Start()
        {
            int* input = stackalloc int[4];
            input[0] = 1; input[1] = 0; input[2] = 0; input[3] = 0;
            IntPtr* slot = stackalloc IntPtr[1];
            int status = GdiplusStartup(slot, input, null);
            token = slot[0];
            return status;
        }

        public static void Stop() => GdiplusShutdown(token);

        // A Graphics over a fresh Canvas of the given size, cleared to a known opaque color with GDI.
        public static IntPtr Open(int width, int height, int background)
        {
            IntPtr dc = Canvas.Open(width, height);
            IntPtr brush = Gdi.CreateSolidBrush(background);
            Rect rect = new Rect { Left = 0, Top = 0, Right = width, Bottom = height };
            Gdi.FillRect(dc, &rect, brush);
            Gdi.DeleteObject(brush);
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateFromHDC(dc, slot);
            return slot[0];
        }

        // Every mixed value, in order, when a debugging harness sets Trace (the oracle leaves it null).
        public static long[] Trace;
        public static int TraceCount;

        public static long Mix(long hash, long value)
        {
            if (Trace != null && TraceCount < Trace.Length) Trace[TraceCount++] = value;
            return unchecked(hash * 1000003 + value);
        }
        public static long Bits(float value)
        {
            float* cell = stackalloc float[1];
            cell[0] = value;
            return *(int*)cell;
        }
    }
}
