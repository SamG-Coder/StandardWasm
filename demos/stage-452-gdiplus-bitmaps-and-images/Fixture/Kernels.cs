using System;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 452 (lane D2 of #329, decision 0135): GDI+ bitmaps and image drawing. Bitmaps live in
    // memory, and drawing targets memory DCs only (no window). Each kernel hashes status codes,
    // out values and pixels; the pixels drawn into Canvas DCs are mixed into the result too.
    public static unsafe class Kernels
    {
        const int Argb = 0x0026200A, Pargb = 0x000E200B, Rgb32 = 0x00022009, Rgb24 = 0x00021808;
        const int Background = 0x336699;

        static IntPtr Bitmap(int width, int height, int format)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateBitmapFromScan0(width, height, 0, format, null, slot);
            return slot[0];
        }

        // A 4x3 pattern with opaque, translucent and transparent pixels.
        static IntPtr Pattern(int format)
        {
            IntPtr bitmap = Bitmap(4, 3, format);
            int* colors = stackalloc int[12];
            colors[0] = unchecked((int)0xffff0000); colors[1] = unchecked((int)0xff00ff00); colors[2] = unchecked((int)0xff0000ff); colors[3] = unchecked((int)0x80ffffff);
            colors[4] = unchecked((int)0xff000000); colors[5] = 0x40ff8000; colors[6] = -1; colors[7] = unchecked((int)0xff808080);
            colors[8] = 0; colors[9] = unchecked((int)0xff102030); colors[10] = unchecked((int)0xc0405060); colors[11] = unchecked((int)0xff00ffff);
            for (int i = 0; i < 12; i++) GdipBitmapSetPixel(bitmap, i % 4, i / 4, colors[i]);
            return bitmap;
        }

        static long Pixels(IntPtr bitmap, long result)
        {
            int* size = stackalloc int[2];
            int* pixel = stackalloc int[1];
            GdipGetImageWidth(bitmap, size);
            GdipGetImageHeight(bitmap, size + 1);
            result = Mix(Mix(result, size[0]), size[1]);
            for (int y = 0; y < size[1]; y++)
                for (int x = 0; x < size[0]; x++)
                {
                    result = Mix(result, GdipBitmapGetPixel(bitmap, x, y, pixel));
                    result = Mix(result, *pixel);
                }
            return result;
        }

        static long Raw(IntPtr bitmap, int format, long result)
        {
            int* data = stackalloc int[6];
            result = Mix(result, GdipBitmapLockBits(bitmap, null, 1, format, data));
            byte* scan0 = (byte*)data[4];
            for (int y = 0; y < data[1]; y++)
                for (int x = 0; x < data[2]; x++) result = Mix(result, scan0[y * data[2] + x]);
            result = Mix(result, Mix(data[0], data[2]));
            return Mix(result, GdipBitmapUnlockBits(bitmap, data));
        }

        public static long BitmapFormats()
        {
            long result = Start();
            int* value = stackalloc int[1];
            byte* guid = stackalloc byte[16];
            IntPtr* slot = stackalloc IntPtr[1];
            int* formats = stackalloc int[4];
            formats[0] = Argb; formats[1] = Pargb; formats[2] = Rgb32; formats[3] = Rgb24;
            for (int f = 0; f < 4; f++)
            {
                IntPtr bitmap = Bitmap(3, 2, formats[f]);
                result = Mix(result, GdipGetImagePixelFormat(bitmap, value)); result = Mix(result, *value);
                result = Mix(result, GdipGetImageFlags(bitmap, value)); result = Mix(result, *value);
                result = Mix(result, GdipGetImageType(bitmap, value)); result = Mix(result, *value);
                result = Mix(result, GdipGetImageRawFormat(bitmap, guid));
                for (int i = 0; i < 16; i++) result = Mix(result, guid[i]);
                result = Mix(result, GdipImageGetFrameDimensionsCount(bitmap, value)); result = Mix(result, *value);
                result = Mix(result, GdipImageGetFrameDimensionsList(bitmap, guid, 1));
                for (int i = 0; i < 16; i++) result = Mix(result, guid[i]);
                result = Mix(result, GdipImageGetFrameCount(bitmap, guid, value)); result = Mix(result, *value);
                result = Mix(result, GdipImageSelectActiveFrame(bitmap, guid, 0));
                result = Mix(result, GdipImageForceValidation(bitmap));
                result = Pixels(bitmap, result);
                result = Mix(result, GdipBitmapGetPixel(bitmap, 3, 0, value));
                result = Mix(result, GdipBitmapSetPixel(bitmap, 0, -1, 0));
                result = Mix(result, GdipDisposeImage(bitmap));
            }
            result = Mix(result, GdipCreateBitmapFromScan0(3, 2, 0, 0, null, slot));
            result = Mix(result, GdipCreateBitmapFromScan0(0, 2, 0, Argb, null, slot));
            Stop();
            return result;
        }

        public static long PixelConversions()
        {
            long result = Start();
            int* alphas = stackalloc int[8];
            alphas[0] = 0; alphas[1] = 1; alphas[2] = 64; alphas[3] = 127; alphas[4] = 128; alphas[5] = 200; alphas[6] = 254; alphas[7] = 255;
            int* values = stackalloc int[5];
            values[0] = 0; values[1] = 1; values[2] = 0x33; values[3] = 0x80; values[4] = 0xff;
            int* formats = stackalloc int[4];
            formats[0] = Argb; formats[1] = Pargb; formats[2] = Rgb32; formats[3] = Rgb24;
            for (int f = 0; f < 4; f++)
            {
                IntPtr bitmap = Bitmap(8, 5, formats[f]);
                for (int a = 0; a < 8; a++)
                    for (int v = 0; v < 5; v++)
                        GdipBitmapSetPixel(bitmap, a, v, (alphas[a] << 24) | (values[v] << 16) | (0x40 << 8) | (255 - values[v]));
                result = Pixels(bitmap, result);
                for (int g = 0; g < 4; g++) result = Raw(bitmap, formats[g], result);
                GdipDisposeImage(bitmap);
            }
            Stop();
            return result;
        }

        public static long CallerScan0()
        {
            long result = Start();
            byte* buffer = stackalloc byte[48];
            for (int i = 0; i < 48; i++) buffer[i] = (byte)(i * 7);
            IntPtr* slot = stackalloc IntPtr[1];
            int* pixel = stackalloc int[1];
            result = Mix(result, GdipCreateBitmapFromScan0(3, 3, 13, Argb, buffer, slot));     // stride not a multiple of 4
            result = Mix(result, GdipCreateBitmapFromScan0(3, 3, 16, Argb, buffer, slot));
            result = Mix(result, GdipBitmapGetPixel(slot[0], 1, 1, pixel));
            result = Mix(result, *pixel);
            result = Mix(result, GdipBitmapSetPixel(slot[0], 2, 2, 0x11223344));
            buffer[16] = 0xaa;                                                                 // the bitmap reads the caller's memory
            result = Pixels(slot[0], result);
            for (int i = 0; i < 48; i++) result = Mix(result, buffer[i]);
            result = Mix(result, GdipDisposeImage(slot[0]));
            result = Mix(result, GdipCreateBitmapFromScan0(3, 3, 12, Rgb24, buffer, slot));
            result = Pixels(slot[0], result);
            GdipDisposeImage(slot[0]);
            Stop();
            return result;
        }

        public static long LockBits()
        {
            long result = Start();
            IntPtr bitmap = Pattern(Argb);
            int* rect = stackalloc int[4];
            int* data = stackalloc int[6];
            int* pixel = stackalloc int[1];
            rect[0] = 1; rect[1] = 1; rect[2] = 2; rect[3] = 2;
            result = Mix(result, GdipBitmapLockBits(bitmap, rect, 3, Pargb, data));
            result = Mix(result, Mix(Mix(data[0], data[1]), Mix(data[2], data[3])));
            int* row = (int*)data[4];
            result = Mix(Mix(result, row[0]), row[1]);
            row[0] = unchecked((int)0x80400000);                                               // premultiplied write
            result = Mix(result, GdipBitmapLockBits(bitmap, rect, 1, Argb, data + 0));         // already locked
            result = Mix(result, GdipBitmapGetPixel(bitmap, 0, 0, pixel));
            result = Mix(result, GdipBitmapSetPixel(bitmap, 0, 0, 0));
            result = Mix(result, GdipBitmapUnlockBits(bitmap, data));
            result = Mix(result, GdipBitmapUnlockBits(bitmap, data));                          // not locked
            rect[0] = 0; rect[1] = 0; rect[2] = 4; rect[3] = 3;
            result = Mix(result, GdipBitmapLockBits(bitmap, rect, 2, Rgb24, data));           // write-only conversion
            byte* bytes = (byte*)data[4];
            for (int i = 0; i < data[2] * 3; i++) bytes[i] = (byte)(i * 11);
            result = Mix(result, GdipBitmapUnlockBits(bitmap, data));
            result = Pixels(bitmap, result);
            // A caller buffer (ImageLockModeUserInputBuf).
            int* user = stackalloc int[12];
            data[2] = 16; data[4] = (int)user;
            result = Mix(result, GdipBitmapLockBits(bitmap, null, 5, Argb, data));
            for (int i = 0; i < 12; i++) result = Mix(result, user[i]);
            result = Mix(result, GdipBitmapUnlockBits(bitmap, data));
            rect[0] = 3; rect[1] = 0; rect[2] = 2; rect[3] = 1;
            result = Mix(result, GdipBitmapLockBits(bitmap, rect, 1, Argb, data));             // past the edge
            GdipDisposeImage(bitmap);
            Stop();
            return result;
        }

        public static long BitmapGraphics()
        {
            long result = Start();
            int* formats = stackalloc int[4];
            formats[0] = Argb; formats[1] = Pargb; formats[2] = Rgb32; formats[3] = Rgb24;
            IntPtr* slot = stackalloc IntPtr[1];
            for (int f = 0; f < 4; f++)
            {
                IntPtr bitmap = Pattern(formats[f]);
                result = Mix(result, GdipGetImageGraphicsContext(bitmap, slot));
                IntPtr g = slot[0];
                GdipCreateSolidFill(unchecked((int)0x80ff0033), slot);
                result = Mix(result, GdipFillRectangle(g, slot[0], 0, 0, 3, 2));
                GdipSetSolidFillColor(slot[0], unchecked((int)0xff2040ff));
                result = Mix(result, GdipFillRectangle(g, slot[0], 2, 1, 2, 2));
                GdipSetClipRect(g, 0, 2, 1, 1, 0);
                result = Mix(result, GdipGraphicsClear(g, 0x40336699));
                GdipDeleteBrush(slot[0]);
                result = Mix(result, GdipDeleteGraphics(g));
                result = Pixels(bitmap, result);
                result = Raw(bitmap, formats[f], result);
                GdipDisposeImage(bitmap);
            }
            Stop();
            return result;
        }

        public static long BitmapDeviceContext() => DeviceContextOn(Argb);
        public static long OpaqueBitmapDeviceContext() => DeviceContextOn(Rgb24);

        static long DeviceContextOn(int format)
        {
            long result = Start();
            IntPtr bitmap = Pattern(format);
            IntPtr* slot = stackalloc IntPtr[2];
            result = Mix(result, GdipGetImageGraphicsContext(bitmap, slot));
            result = Mix(result, GdipGetDC(slot[0], slot + 1));
            result = Mix(result, slot[1] != IntPtr.Zero ? 1 : 0);
            result = Mix(result, Gdi.GetPixel(slot[1], 3, 0));
            result = Mix(result, Gdi.GetPixel(slot[1], 1, 1));
            IntPtr brush = Gdi.CreateSolidBrush(0x00102030);
            Rect rect = new Rect { Left = 1, Top = 0, Right = 3, Bottom = 1 };
            result = Mix(result, Gdi.FillRect(slot[1], &rect, brush));
            Gdi.DeleteObject(brush);
            result = Mix(result, GdipReleaseDC(slot[0], slot[1]));
            result = Mix(result, GdipDeleteGraphics(slot[0]));
            result = Pixels(bitmap, result);
            GdipDisposeImage(bitmap);
            Stop();
            return result;
        }

        public static long DrawImageUnscaled()
        {
            long result = Start();
            IntPtr g = Open(16, 12, Background);
            IntPtr argb = Pattern(Argb), pargb = Pattern(Pargb), rgb = Pattern(Rgb32), rgb24 = Pattern(Rgb24);
            result = Mix(result, GdipDrawImage(g, argb, 1, 1));
            result = Mix(result, GdipDrawImage(g, pargb, 6, 1));
            result = Mix(result, GdipDrawImage(g, rgb, 11, 1));
            result = Mix(result, GdipDrawImage(g, rgb24, 1, 6));
            result = Mix(result, GdipDrawImageRect(g, argb, 6, 6, 4, 3));
            GdipSetClipRect(g, 12, 6, 2, 10, 0);
            result = Mix(result, GdipDrawImage(g, argb, 11, 6));                    // clipped
            GdipSetClipRect(g, 0, 0, 16, 12, 0);
            GdipTranslateWorldTransform(g, 13, 9, 0);
            result = Mix(result, GdipDrawImage(g, rgb24, 0, 0));                    // past the canvas edge
            result = Mix(result, GdipDrawImageRectRect(g, argb, -12, 1, 2, 2, 1, 1, 2, 2, 2, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
            GdipDisposeImage(argb); GdipDisposeImage(pargb); GdipDisposeImage(rgb); GdipDisposeImage(rgb24);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        static long Scaled(int mode)
        {
            long result = Start();
            IntPtr g = Open(24, 16, Background);
            IntPtr source = Pattern(Rgb24), alpha = Pattern(Argb);
            result = Mix(result, GdipSetInterpolationMode(g, mode));
            result = Mix(result, GdipDrawImageRect(g, source, 0, 0, 8, 6));
            result = Mix(result, GdipDrawImageRect(g, alpha, 9, 0, 12, 9));
            result = Mix(result, GdipDrawImageRect(g, source, 0, 7, 2, 1.5f));
            result = Mix(result, GdipDrawImageRect(g, source, 3, 7, 6, 4.5f));
            result = Mix(result, GdipDrawImageRectRect(g, source, 0, 12, 6, 4, 1, 0, 2, 2, 2, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
            result = Mix(result, GdipDrawImage(g, alpha, 9.5f, 10.25f));
            GdipDisposeImage(source); GdipDisposeImage(alpha);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long DrawImageNearestNeighbor() => Scaled(5);
        public static long DrawImageBilinear() => Scaled(3);
        public static long DrawImageHighQualityBicubic() => Scaled(7);

        public static long HBitmapRoundTrip()
        {
            long result = Start();
            IntPtr dc = Canvas.Open(5, 4);
            IntPtr brush = Gdi.CreateSolidBrush(0x00406080);
            Rect rect = new Rect { Left = 1, Top = 1, Right = 4, Bottom = 3 };
            Gdi.FillRect(dc, &rect, brush);
            Gdi.DeleteObject(brush);
            IntPtr* slot = stackalloc IntPtr[2];
            int* value = stackalloc int[1];
            result = Mix(result, GdipCreateBitmapFromHBITMAP(Canvas.Bitmap, IntPtr.Zero, slot));
            result = Mix(result, GdipGetImagePixelFormat(slot[0], value));
            result = Mix(result, *value);
            result = Pixels(slot[0], result);
            GdipDisposeImage(slot[0]);
            IntPtr pattern = Pattern(Argb);
            result = Mix(result, GdipCreateHBITMAPFromBitmap(pattern, slot + 1, unchecked((int)0xff20c040)));
            IntPtr source = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous = Gdi.SelectObject(source, slot[1]);
            result = Mix(result, Gdi.BitBlt(dc, 0, 0, 4, 3, source, 0, 0, 0x00CC0020));
            Gdi.SelectObject(source, previous);
            Gdi.DeleteDC(source);
            Gdi.DeleteObject(slot[1]);
            result = Mix(result, GdipCreateHBITMAPFromBitmap(pattern, slot + 1, 0x00000000));
            Gdi.DeleteObject(slot[1]);
            GdipDisposeImage(pattern);
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long RotateFlip()
        {
            long result = Start();
            IntPtr bitmap = Pattern(Argb);
            for (int type = 0; type <= 8; type++)
            {
                result = Mix(result, GdipImageRotateFlip(bitmap, type));
                result = Pixels(bitmap, result);
            }
            IntPtr* slot = stackalloc IntPtr[1];
            result = Mix(result, GdipCloneImage(bitmap, slot));
            result = Pixels(slot[0], result);
            GdipDisposeImage(slot[0]);
            GdipDisposeImage(bitmap);
            Stop();
            return result;
        }
        // ---------------------------------------------------------------- part 2: attributes and textures

        static IntPtr Attributes()
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateImageAttributes(slot);
            return slot[0];
        }

        static long DrawThrough(IntPtr g, IntPtr image, float x, float y, float width, float height, IntPtr attributes, long result)
        {
            int* size = stackalloc int[2];
            GdipGetImageWidth(image, size);
            GdipGetImageHeight(image, size + 1);
            return Mix(result, GdipDrawImageRectRect(g, image, x, y, width, height, 0, 0, size[0], size[1], 2, attributes, IntPtr.Zero, IntPtr.Zero));
        }

        static void Identity(float* m)
        {
            for (int i = 0; i < 25; i++) m[i] = 0;
            m[0] = 1; m[6] = 1; m[12] = 1; m[18] = 1; m[24] = 1;
        }

        public static long ColorMatrices()
        {
            long result = Start();
            IntPtr source = Bitmap(10, 1, Argb);
            int* colors = stackalloc int[10];
            colors[0] = unchecked((int)0xffff0000); colors[1] = unchecked((int)0xff336699); colors[2] = unchecked((int)0x80336699); colors[3] = 0x40ffffff;
            colors[4] = unchecked((int)0xff010203); colors[5] = unchecked((int)0xfffefdfc); colors[6] = 0x00ffffff; colors[7] = unchecked((int)0xc0808080);
            colors[8] = unchecked((int)0xff7f7f7f); colors[9] = 0x7fff8040;
            for (int i = 0; i < 10; i++) GdipBitmapSetPixel(source, i, 0, colors[i]);
            float* m = stackalloc float[25];
            IntPtr* slot = stackalloc IntPtr[1];
            for (int variant = 0; variant < 7; variant++)
            {
                Identity(m);
                int flags = 0;
                if (variant == 1) { m[0] = 0.5f; m[6] = 0.5f; m[12] = 0.5f; }
                if (variant == 2) m[18] = 0.5f;
                if (variant == 3) { m[20] = 0.2f; m[21] = 0.1f; m[23] = -0.3f; }
                if (variant >= 4 && variant <= 5)
                {
                    // ControlPaint's disabled-image matrix.
                    for (int i = 0; i < 25; i++) m[i] = 0;
                    m[0] = m[1] = m[2] = 0.2125f; m[5] = m[6] = m[7] = 0.2577f; m[10] = m[11] = m[12] = 0.0361f;
                    m[18] = 1; m[20] = m[21] = m[22] = 0.38f; m[24] = 1;
                    flags = variant == 5 ? 1 : 0;
                }
                if (variant == 6) { m[0] = 1f / 3; m[18] = 0.7f; m[5] = 0.25f; }
                IntPtr attributes = Attributes();
                result = Mix(result, GdipSetImageAttributesColorMatrix(attributes, 0, 1, m, null, flags));
                IntPtr target = Bitmap(10, 1, Pargb);
                GdipGetImageGraphicsContext(target, slot);
                result = DrawThrough(slot[0], source, 0, 0, 10, 1, attributes, result);
                GdipDeleteGraphics(slot[0]);
                result = Raw(target, Pargb, result);
                GdipDisposeImage(target);
                result = Mix(result, GdipDisposeImageAttributes(attributes));
            }
            IntPtr bad = Attributes();
            result = Mix(result, GdipSetImageAttributesColorMatrix(bad, 0, 1, null, null, 0));
            result = Mix(result, GdipSetImageAttributesColorMatrix(bad, 5, 1, m, null, 0));
            result = Mix(result, GdipSetImageAttributesColorMatrix(bad, 0, 1, m, null, 3));
            GdipDisposeImageAttributes(bad);
            GdipDisposeImage(source);
            Stop();
            return result;
        }

        public static long ColorKeysAndRemaps()
        {
            long result = Start();
            IntPtr g = Open(12, 4, Background);
            IntPtr two = Bitmap(2, 1, Argb);
            GdipBitmapSetPixel(two, 0, 0, unchecked((int)0xffff0000));
            GdipBitmapSetPixel(two, 1, 0, unchecked((int)0xff00ff00));
            int* map = stackalloc int[4];
            map[0] = unchecked((int)0xffff0000); map[1] = unchecked((int)0xff0000ff);
            map[2] = unchecked((int)0xff00ff00); map[3] = 0x4000ff00;
            float* m = stackalloc float[25];
            Identity(m);
            m[0] = 0; m[2] = 1; m[10] = 1; m[12] = 0;                                   // swap red and blue
            IntPtr remapKey = Attributes();
            result = Mix(result, GdipSetImageAttributesRemapTable(remapKey, 0, 1, 1, map));
            result = Mix(result, GdipSetImageAttributesColorKeys(remapKey, 0, 1, unchecked((int)0xff0000f0), unchecked((int)0xff0000ff)));
            result = DrawThrough(g, two, 0, 0, 2, 1, remapKey, result);
            IntPtr matrixKey = Attributes();
            GdipSetImageAttributesColorMatrix(matrixKey, 0, 1, m, null, 0);
            GdipSetImageAttributesColorKeys(matrixKey, 0, 1, unchecked((int)0xff0000f0), unchecked((int)0xff0000ff));
            result = DrawThrough(g, two, 3, 0, 2, 1, matrixKey, result);
            IntPtr remapMatrix = Attributes();
            GdipSetImageAttributesRemapTable(remapMatrix, 0, 1, 2, map);
            GdipSetImageAttributesColorMatrix(remapMatrix, 0, 1, m, null, 0);
            result = DrawThrough(g, two, 6, 0, 2, 1, remapMatrix, result);
            // Bitmap-type settings replace the Default ones.
            IntPtr typed = Attributes();
            GdipSetImageAttributesColorMatrix(typed, 0, 1, m, null, 0);
            GdipSetImageAttributesRemapTable(typed, 1, 1, 1, map);
            result = DrawThrough(g, two, 9, 0, 2, 1, typed, result);
            IntPtr four = Bitmap(4, 1, Argb);
            GdipBitmapSetPixel(four, 0, 0, unchecked((int)0xff141e28)); GdipBitmapSetPixel(four, 1, 0, unchecked((int)0x80141e28));
            GdipBitmapSetPixel(four, 2, 0, unchecked((int)0xff0a1428)); GdipBitmapSetPixel(four, 3, 0, unchecked((int)0xff15201e));
            IntPtr keys = Attributes();
            GdipSetImageAttributesColorKeys(keys, 0, 1, 0x000a141e, 0x00141e28);
            result = DrawThrough(g, four, 0, 2, 4, 1, keys, result);
            result = Mix(result, GdipSetImageAttributesColorKeys(keys, 0, 0, 0, 0));        // disabled again
            result = DrawThrough(g, four, 5, 2, 4, 1, keys, result);
            result = Mix(result, GdipSetImageAttributesRemapTable(keys, 0, 1, 0, map));
            GdipDisposeImageAttributes(remapKey); GdipDisposeImageAttributes(matrixKey); GdipDisposeImageAttributes(remapMatrix);
            GdipDisposeImageAttributes(typed); GdipDisposeImageAttributes(keys);
            GdipDisposeImage(two); GdipDisposeImage(four);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long WrapModes()
        {
            long result = Start();
            IntPtr g = Open(26, 7, Background);
            IntPtr source = Pattern(Argb);
            for (int wrap = 0; wrap <= 4; wrap++)
            {
                IntPtr attributes = Attributes();
                result = Mix(result, GdipSetImageAttributesWrapMode(attributes, wrap, unchecked((int)0x80ffffff), 0));
                result = DrawThrough(g, source, wrap * 5, 0, 5, 4, attributes, result);
                GdipSetInterpolationMode(g, 5);
                result = DrawThrough(g, source, wrap * 5, 4, 5, 3, attributes, result);
                GdipSetInterpolationMode(g, 3);
                GdipDisposeImageAttributes(attributes);
            }
            IntPtr none = Attributes();
            result = DrawThrough(g, source, 25, 0, 1, 7, none, result);
            result = Mix(result, GdipSetImageAttributesWrapMode(none, 5, 0, 0));
            GdipDisposeImageAttributes(none);
            GdipDisposeImage(source);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long TextureBrushes()
        {
            long result = Start();
            IntPtr g = Open(30, 10, Background);
            IntPtr source = Pattern(Argb);
            IntPtr* slot = stackalloc IntPtr[3];
            for (int wrap = 0; wrap <= 4; wrap++)
            {
                result = Mix(result, GdipCreateTexture(source, wrap, slot));
                result = Mix(result, GdipFillRectangle(g, slot[0], wrap * 6, 0, 6, 7));
                GdipDeleteBrush(slot[0]);
            }
            result = Mix(result, GdipCreateTexture(source, 5, slot));
            GdipCreateTexture(source, 0, slot);
            GdipCreateMatrix2(1, 0, 0, 1, 2, -1, slot + 1);
            result = Mix(result, GdipSetTextureTransform(slot[0], slot[1]));
            GdipCreateMatrix(slot + 2);
            result = Mix(result, GdipGetTextureTransform(slot[0], slot[2]));
            float* elements = stackalloc float[6];
            GdipGetMatrixElements(slot[2], elements);
            for (int i = 0; i < 6; i++) result = Mix(result, Bits(elements[i]));
            result = Mix(result, GdipFillRectangle(g, slot[0], 0, 7, 30, 3));
            IntPtr pen = IntPtr.Zero;
            IntPtr* penSlot = stackalloc IntPtr[1];
            result = Mix(result, GdipCreatePen2(slot[0], 1, 2, penSlot));
            pen = penSlot[0];
            result = Mix(result, GdipDrawLine(g, pen, 0, 8, 29, 8));
            GdipDeletePen(pen);
            GdipDeleteMatrix(slot[1]); GdipDeleteMatrix(slot[2]);
            result = Mix(result, GdipDeleteBrush(slot[0]));
            GdipDisposeImage(source);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long PropertyItems()
        {
            long result = Start();
            IntPtr bitmap = Pattern(Argb);
            int* size = stackalloc int[1];
            byte* item = stackalloc byte[64];
            *size = 1234;
            result = Mix(result, GdipGetPropertyItemSize(bitmap, 0x0320, size));
            result = Mix(result, *size);
            result = Mix(result, GdipGetPropertyItem(bitmap, 0x0320, 64, item));
            result = Mix(result, GdipGetPropertyItemSize(bitmap, 0x0320, null));
            GdipDisposeImage(bitmap);
            Stop();
            return result;
        }
        // Texture brushes under scaling transforms, sampled by the graphics' interpolation mode.
        public static long ScaledTextures()
        {
            long result = Start();
            IntPtr g = Open(24, 12, Background);
            IntPtr source = Pattern(Argb);
            IntPtr* slot = stackalloc IntPtr[2];
            GdipCreateTexture(source, 0, slot);
            GdipCreateMatrix2(2, 0, 0, 2, 1, 0, slot + 1);
            result = Mix(result, GdipSetTextureTransform(slot[0], slot[1]));
            result = Mix(result, GdipFillRectangle(g, slot[0], 0, 0, 12, 6));
            GdipDeleteMatrix(slot[1]);
            GdipCreateMatrix2(1.5f, 0, 0, 0.75f, 0.5f, 0.25f, slot + 1);
            GdipSetTextureTransform(slot[0], slot[1]);
            result = Mix(result, GdipFillRectangle(g, slot[0], 12, 0, 12, 6));
            GdipDeleteMatrix(slot[1]);
            GdipSetInterpolationMode(g, 5);
            GdipCreateMatrix2(3, 0, 0, 2, 0, 0, slot + 1);
            GdipSetTextureTransform(slot[0], slot[1]);
            result = Mix(result, GdipFillRectangle(g, slot[0], 0, 6, 24, 6));
            GdipDeleteMatrix(slot[1]);
            GdipDeleteBrush(slot[0]);
            GdipDisposeImage(source);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }
        // Texture brushes under mirroring (negative-scale) transforms.
        public static long MirroredTextures()
        {
            long result = Start();
            IntPtr g = Open(24, 8, Background);
            IntPtr source = Pattern(Argb);
            IntPtr* slot = stackalloc IntPtr[2];
            GdipCreateTexture(source, 0, slot);
            GdipCreateMatrix2(-1, 0, 0, 1, 12, 0, slot + 1);
            result = Mix(result, GdipSetTextureTransform(slot[0], slot[1]));
            result = Mix(result, GdipFillRectangle(g, slot[0], 0, 0, 12, 4));
            GdipDeleteMatrix(slot[1]);
            GdipCreateMatrix2(-2, 0, 0, -1.5f, 11, 7.5f, slot + 1);
            GdipSetTextureTransform(slot[0], slot[1]);
            result = Mix(result, GdipFillRectangle(g, slot[0], 12, 0, 12, 8));
            GdipDeleteMatrix(slot[1]);
            GdipCreateMatrix2(1.5f, 0, 0, -1, 0.5f, 3, slot + 1);
            GdipSetTextureTransform(slot[0], slot[1]);
            result = Mix(result, GdipFillRectangle(g, slot[0], 0, 4, 12, 4));
            GdipDeleteMatrix(slot[1]);
            GdipDeleteBrush(slot[0]);
            GdipDisposeImage(source);
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }
    }
}
