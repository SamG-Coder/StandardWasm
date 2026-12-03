using System.Drawing;
using System.IO;

namespace FromStreamFixture
{
    // Stage 640 (#448, #329 lane C2): System.Drawing's own Image.FromStream and new Bitmap(Stream) over a
    // MemoryStream. WinForms' System.Drawing hands GDI+ a COM-callable IStream (ComManagedStream in
    // System.Private.Windows.Core) through ComWrappers, and GDI+ reads the managed stream through it. Every
    // kernel decodes one PNG or BMP file and hashes what the image reports: size, pixel format,
    // flags and every GetPixel value. Captured keeps the ARGB pixels as evidence for a mismatch.
    public static partial class Kernels
    {
        public static int[] Captured;
        public static int CapturedWidth, CapturedHeight;

        public static long ImageFromStreamPngRgba8() => DecodeImage(PngRgba8Bytes);
        public static long ImageFromStreamPngPalette8() => DecodeImage(PngPalette8Bytes);
        public static long ImageFromStreamPngGray8() => DecodeImage(PngGray8Bytes);
        public static long ImageFromStreamBmp24() => DecodeImage(Bmp24Bytes);
        public static long BitmapFromStreamPngRgba8() => DecodeBitmap(PngRgba8Bytes);
        public static long BitmapFromStreamBmp8() => DecodeBitmap(Bmp8Bytes);

        static long DecodeImage(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            using (Image image = Image.FromStream(stream))
                return Describe((Bitmap)image);
        }

        static long DecodeBitmap(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            using (var bitmap = new Bitmap(stream))
                return Describe(bitmap);
        }

        static long Describe(Bitmap bitmap)
        {
            int width = bitmap.Width, height = bitmap.Height;
            long hash = 17;
            hash = Mix(hash, width);
            hash = Mix(hash, height);
            hash = Mix(hash, (int)bitmap.PixelFormat);
            hash = Mix(hash, bitmap.Flags);
            var pixels = new int[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int argb = bitmap.GetPixel(x, y).ToArgb();
                    pixels[y * width + x] = argb;
                    hash = Mix(hash, argb);
                }
            Captured = pixels;
            CapturedWidth = width;
            CapturedHeight = height;
            return hash;
        }

        static long Mix(long hash, int value) => unchecked(hash * 1000003 + (uint)value);
    }
}
