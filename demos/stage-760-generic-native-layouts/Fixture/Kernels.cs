using System.Runtime.InteropServices;

namespace GenericLayouts
{
    // CsWin32's shapes: BITMAPINFO ends in a variable-length colour table typed as a generic one-element struct.
    public struct VariableLengthInlineArray<T> where T : unmanaged { internal T e0; }
    public struct RGBQUAD { public byte rgbBlue, rgbGreen, rgbRed, rgbReserved; }
    public struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }
    public struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public VariableLengthInlineArray<RGBQUAD> bmiColors; }

    public static unsafe class Kernels
    {
        // BufferedGraphicsContext.CreateCompatibleDIB: sizeof(BITMAPINFO) + 256 * sizeof(RGBQUAD).
        public static int BitmapInfoSize() => sizeof(BITMAPINFO) * 1000 + sizeof(BITMAPINFO) + 256 * sizeof(RGBQUAD);

        // CreateCompatibleDIB's buffer: stackalloc sizeof(BITMAPINFO) + 256 * sizeof(RGBQUAD), then header fields
        // written through a BITMAPINFO*, then read back as raw words.
        public static int HeaderThroughPointer()
        {
            byte* buffer = stackalloc byte[sizeof(BITMAPINFO) + 256 * sizeof(RGBQUAD)];
            var info = (BITMAPINFO*)buffer;
            info->bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
            info->bmiHeader.biWidth = 64;
            info->bmiHeader.biHeight = -32;
            info->bmiHeader.biPlanes = 1;
            info->bmiHeader.biBitCount = 32;
            int* words = (int*)buffer;
            return words[0] * 1000000 + words[1] * 1000 + words[2] + (buffer[12] + buffer[14] * 3) * 7;
        }
    }
}
