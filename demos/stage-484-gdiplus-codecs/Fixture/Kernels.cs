using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 484 (lane D2 of #329, decision 0146): GDI+ decodes PNG and BMP files from a memory
    // stream. Each Decode kernel (Images.g.cs) records what GDI+ reports about one file into
    // Canvas.Captured, which the oracle keeps as evidence, and returns its hash. No window is used.
    public static unsafe partial class Kernels
    {
        [DllImport("shlwapi")] static extern IntPtr SHCreateMemStream(byte* data, int size);
        [DllImport("gdiplus")] static extern int GdipCreateBitmapFromStream(IntPtr stream, IntPtr* bitmap);
        [DllImport("gdiplus")] static extern int GdipLoadImageFromStream(IntPtr stream, IntPtr* image);
        [DllImport("gdiplus")] static extern int GdipGetImageHorizontalResolution(IntPtr image, float* resolution);
        [DllImport("gdiplus")] static extern int GdipGetImageVerticalResolution(IntPtr image, float* resolution);
        [DllImport("gdiplus")] static extern int GdipGetImagePaletteSize(IntPtr image, int* size);
        [DllImport("gdiplus")] static extern int GdipGetImagePalette(IntPtr image, int* palette, int size);

        static int[] record;
        static int length;
        static void Put(int value) { if (length < record.Length) record[length++] = value; }

        // Status, pixel format, size, flags, raw format, resolutions, palette, every GetPixel value,
        // then LockBits(ReadOnly) in the image's own pixel format: stride and every byte.
        static long Decode(byte[] bytes, bool headerOnly)
        {
            record = new int[8192];
            length = 0;
            Start();
            // A copy on the stack rather than `fixed`: the compiler does not yet pin array elements
            // (ldelema into a pinned local). SHCreateMemStream copies the bytes anyway.
            byte* data = stackalloc byte[bytes.Length];
            for (int i = 0; i < bytes.Length; i++) data[i] = bytes[i];
            IntPtr stream = SHCreateMemStream(data, bytes.Length);
            IntPtr* slot = stackalloc IntPtr[1];
            int status = GdipCreateBitmapFromStream(stream, slot);
            Put(status);
            if (status == 0)
            {
                IntPtr image = slot[0];
                int* value = stackalloc int[8];
                float* resolution = stackalloc float[1];
                byte* guid = stackalloc byte[16];
                GdipGetImagePixelFormat(image, value); int format = *value; Put(format);
                GdipGetImageWidth(image, value); int width = *value; Put(width);
                GdipGetImageHeight(image, value); int height = *value; Put(height);
                GdipGetImageFlags(image, value); Put(*value);
                GdipGetImageRawFormat(image, guid); Put(*(int*)guid);
                GdipGetImageHorizontalResolution(image, resolution); Put(*(int*)resolution);
                GdipGetImageVerticalResolution(image, resolution); Put(*(int*)resolution);
                int paletteSize;
                GdipGetImagePaletteSize(image, value); paletteSize = *value; Put(paletteSize);
                if (paletteSize >= 8 && paletteSize <= 4096)
                {
                    int* palette = stackalloc int[paletteSize / 4];
                    Put(GdipGetImagePalette(image, palette, paletteSize));
                    for (int i = 0; i < paletteSize / 4; i++) Put(palette[i]);
                }
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        GdipBitmapGetPixel(image, x, y, value);
                        Put(*value);
                    }
                int* rect = stackalloc int[4];
                rect[0] = 0; rect[1] = 0; rect[2] = width; rect[3] = height;
                int* locked = stackalloc int[6];
                int lockStatus = GdipBitmapLockBits(image, rect, 1, format, locked);
                Put(lockStatus);
                if (lockStatus == 0)
                {
                    int stride = locked[2];
                    Put(stride);
                    byte* scan0 = (byte*)locked[4];
                    // The bytes that hold pixels, four to a value; GDI+ leaves the row padding
                    // uninitialized.
                    int rowBytes = (width * ((format >> 8) & 0xff) + 7) / 8;
                    for (int y = 0; y < height; y++)
                        for (int i = 0; i < rowBytes; i += 4)
                        {
                            int word = 0;
                            for (int k = 0; k < 4 && i + k < rowBytes; k++) word |= scan0[y * stride + i + k] << (8 * k);
                            Put(word);
                        }
                    GdipBitmapUnlockBits(image, locked);
                }
                GdipDisposeImage(image);
            }
            Stop();
            return Finish(headerOnly);
        }

        // Metadata for an image handle: pixel format, size, flags, raw format, resolutions and the
        // palette.
        static void Describe(IntPtr image)
        {
            int* value = stackalloc int[2];
            float* resolution = stackalloc float[1];
            byte* guid = stackalloc byte[16];
            GdipGetImagePixelFormat(image, value); Put(*value);
            GdipGetImageWidth(image, value); Put(*value);
            GdipGetImageHeight(image, value); Put(*value);
            GdipGetImageFlags(image, value); Put(*value);
            GdipGetImageRawFormat(image, guid); Put(*(int*)guid);
            GdipGetImageHorizontalResolution(image, resolution); Put(*(int*)resolution);
            GdipGetImageVerticalResolution(image, resolution); Put(*(int*)resolution);
            GdipGetImagePaletteSize(image, value);
            int size = *value;
            Put(size);
            if (size >= 8 && size <= 4096)
            {
                int* palette = stackalloc int[size / 4];
                Put(GdipGetImagePalette(image, palette, size));
                for (int i = 0; i < size / 4; i++) Put(palette[i]);
            }
        }

        static IntPtr DecodeOnly(byte[] bytes)
        {
            byte* data = stackalloc byte[bytes.Length];
            for (int i = 0; i < bytes.Length; i++) data[i] = bytes[i];
            IntPtr* slot = stackalloc IntPtr[1];
            Put(GdipCreateBitmapFromStream(SHCreateMemStream(data, bytes.Length), slot));
            return slot[0];
        }

        // Memory bitmaps' metadata, for comparison with decoded images.
        public static long MemoryBitmapMetadata()
        {
            record = new int[256];
            length = 0;
            Start();
            IntPtr* slot = stackalloc IntPtr[1];
            int[] formats = { 0x0026200a, 0x00021808, 0x00022009, 0x000e200b };
            for (int i = 0; i < formats.Length; i++)
            {
                Put(GdipCreateBitmapFromScan0(3, 2, 0, formats[i], null, slot));
                Describe(slot[0]);
                GdipDisposeImage(slot[0]);
            }
            Stop();
            return Finish(false);
        }

        // Operations on decoded images: Graphics and SetPixel on indexed images, LockBits of an
        // indexed image as 32bppARGB, Clone, LoadImageFromStream, and DrawImage of indexed and
        // decoded images onto an ARGB bitmap.
        public static long DecodedImageOperations()
        {
            record = new int[4096];
            length = 0;
            Start();
            IntPtr* slot = stackalloc IntPtr[1];
            int* value = stackalloc int[1];
            IntPtr indexed = DecodeOnly(Bmp4Bytes);
            Put(GdipGetImageGraphicsContext(indexed, slot));
            Put(GdipBitmapSetPixel(indexed, 1, 1, unchecked((int)0xff112233)));
            GdipBitmapGetPixel(indexed, 1, 1, value); Put(*value);
            int* rect = stackalloc int[4];
            rect[0] = 1; rect[1] = 1; rect[2] = 4; rect[3] = 3;
            int* locked = stackalloc int[6];
            Put(GdipBitmapLockBits(indexed, rect, 1, 0x0026200a, locked));
            for (int y = 0; y < 3; y++) for (int x = 0; x < 4; x++) Put(((int*)(locked[4] + y * locked[2]))[x]);
            GdipBitmapUnlockBits(indexed, locked);
            Put(GdipBitmapLockBits(indexed, rect, 3, 0x0026200a, locked));
            GdipBitmapUnlockBits(indexed, locked);
            Put(GdipCloneImage(indexed, slot));
            Describe(slot[0]);
            GdipDisposeImage(slot[0]);
            IntPtr png = DecodeOnly(PngRgba8Bytes);
            Put(GdipCloneImage(png, slot));
            Describe(slot[0]);
            GdipDisposeImage(slot[0]);
            byte* data = stackalloc byte[PngPalette4Bytes.Length];
            for (int i = 0; i < PngPalette4Bytes.Length; i++) data[i] = PngPalette4Bytes[i];
            Put(GdipLoadImageFromStream(SHCreateMemStream(data, PngPalette4Bytes.Length), slot));
            Describe(slot[0]);
            IntPtr loaded = slot[0];
            // Draw each onto a cleared 32bppARGB bitmap and read it back.
            IntPtr[] sources = { indexed, png, loaded };
            for (int s = 0; s < sources.Length; s++)
            {
                GdipCreateBitmapFromScan0(9, 6, 0, 0x0026200a, null, slot);
                IntPtr target = slot[0];
                GdipGetImageGraphicsContext(target, slot);
                GdipGraphicsClear(slot[0], unchecked((int)0x80336699));
                Put(GdipDrawImage(slot[0], sources[s], 1, 1));
                GdipDeleteGraphics(slot[0]);
                for (int y = 0; y < 6; y++) for (int x = 0; x < 9; x++) { GdipBitmapGetPixel(target, x, y, value); Put(*value); }
                GdipDisposeImage(target);
            }
            GdipDisposeImage(indexed);
            GdipDisposeImage(png);
            GdipDisposeImage(loaded);
            Stop();
            return Finish(false);
        }

        static long Finish(bool headerOnly)
        {
            // The record goes through a 32-bpp GDI bitmap and Canvas.Close's GetDIBits, so the
            // runner sees it as pixels: exactly, or per channel for a tolerant kernel, whose hash
            // covers only the status and metadata (the first nine values).
            int* values = stackalloc int[length];
            long header = length;
            for (int i = 0; i < length; i++)
            {
                values[i] = record[i];
                if (i < 9) header = Mix(header, record[i]);
            }
            Canvas.Width = length;
            Canvas.Height = 1;
            Canvas.Dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            Canvas.Bitmap = Gdi.CreateBitmap(length, 1, 1, 32, values);
            Canvas.Previous = Gdi.SelectObject(Canvas.Dc, Canvas.Bitmap);
            long all = Canvas.Close();
            return headerOnly ? header : all;
        }
    }
}
