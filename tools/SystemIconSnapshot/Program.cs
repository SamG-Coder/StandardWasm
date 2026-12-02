using System.Runtime.InteropServices;
using System.Text.Json;

// Captures the shared system icons LoadIconW(NULL, IDI_*) returns on this Windows build (lane D2
// of #329, decision 0139, Stage 483): each icon's size, hotspot, 32-bpp color pixels (as
// GetIconInfo's color bitmap holds them) and AND mask (as its mask bitmap holds them), plus the
// resource frames DrawIconEx draws at 16, 24 and 48 pixels. Those are read back from DrawIconEx
// itself into a memory DC: DI_IMAGE copies the frame's color bits, alpha included, and DI_MASK its
// mask (CopyImage with LR_COPYFROMRESOURCE resamples instead). Run it on the x86 runtime:
//   dotnet build -c Release tools/SystemIconSnapshot
//   "C:/Program Files (x86)/dotnet/dotnet.exe" tools/SystemIconSnapshot/bin/Release/net10.0/SystemIconSnapshot.dll <output.json>
// The output is demos/stage-74-executable-entry/system-icons.json. It reads Windows' own icons
// only through public APIs and draws nothing on screen.
unsafe
{
    var icons = new Dictionary<string, object>();
    IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero);
    object Capture(IntPtr icon)
    {
        Native.ICONINFO info;
        if (Native.GetIconInfo(icon, &info) == 0) throw new InvalidOperationException("GetIconInfo failed");
        Native.BITMAP color, mask;
        Native.GetObjectW(info.hbmColor, sizeof(Native.BITMAP), &color);
        Native.GetObjectW(info.hbmMask, sizeof(Native.BITMAP), &mask);
        int width = color.bmWidth, height = color.bmHeight;
        var pixels = new byte[width * height * 4];
        var header = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
        fixed (byte* p = pixels) if (Native.GetDIBits(dc, info.hbmColor, 0, height, p, &header, 0) != height) throw new InvalidOperationException("color GetDIBits failed");
        // The mask as 1-bpp top-down rows, WORD aligned, as GetBitmapBits returns it.
        var maskRows = new byte[mask.bmWidthBytes * mask.bmHeight];
        fixed (byte* p = maskRows) Native.GetBitmapBits(info.hbmMask, maskRows.Length, p);
        Native.DeleteObject(info.hbmColor);
        Native.DeleteObject(info.hbmMask);
        return new
        {
            width, height, hotspot = new[] { info.xHotspot, info.yHotspot },
            maskWidthBytes = mask.bmWidthBytes, maskHeight = mask.bmHeight,
            pixels = Convert.ToBase64String(pixels), mask = Convert.ToBase64String(maskRows)
        };
    }
    // A frame as DrawIconEx draws it at size x size: DI_IMAGE (SRCCOPY of the color bits) and
    // DI_MASK (SRCCOPY of the mask, white for 1) into a 32-bpp memory DC.
    object Drawn(IntPtr icon, int size)
    {
        IntPtr bitmap = Native.CreateBitmap(size, size, 1, 32, null);
        IntPtr old = Native.SelectObject(dc, bitmap);
        var pixels = new byte[size * size * 4];
        var maskPixels = new byte[size * size * 4];
        Native.DrawIconEx(dc, 0, 0, icon, size, size, 0, IntPtr.Zero, 2);
        fixed (byte* p = pixels) Native.GetBitmapBits(bitmap, pixels.Length, p);
        Native.DrawIconEx(dc, 0, 0, icon, size, size, 0, IntPtr.Zero, 1);
        fixed (byte* p = maskPixels) Native.GetBitmapBits(bitmap, maskPixels.Length, p);
        Native.SelectObject(dc, old);
        Native.DeleteObject(bitmap);
        int widthBytes = (size + 15) / 16 * 2;
        var maskRows = new byte[widthBytes * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (maskPixels[4 * (y * size + x)] != 0) maskRows[y * widthBytes + x / 8] |= (byte)(0x80 >> (x % 8));
        return new { width = size, height = size, hotspot = new[] { size / 2, size / 2 }, maskWidthBytes = widthBytes, maskHeight = size,
            pixels = Convert.ToBase64String(pixels), mask = Convert.ToBase64String(maskRows) };
    }
    for (int id = 32512; id <= 32518; id++)
    {
        IntPtr icon = Native.LoadIconW(IntPtr.Zero, (IntPtr)id);
        if (icon == IntPtr.Zero) throw new InvalidOperationException("LoadIconW(NULL, " + id + ") failed");
        var frames = new Dictionary<string, object>();
        foreach (int size in new[] { 16, 24, 48 }) frames[size.ToString()] = Drawn(icon, size);
        icons[id.ToString()] = new { image = Capture(icon), frames };
    }
    Native.DeleteDC(dc);
    File.WriteAllText(args[0], JsonSerializer.Serialize(new
    {
        source = "LoadIconW(NULL, IDI_*) on Windows " + Environment.OSVersion.Version + ", x86, " + (Environment.Is64BitProcess ? "64" : "32") + "-bit",
        icons
    }) + "\n");
}

static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public int fIcon, xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    [DllImport("user32")] public static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);
    [DllImport("user32")] public static extern int GetIconInfo(IntPtr icon, ICONINFO* info);
    [DllImport("user32")] public static extern IntPtr CopyImage(IntPtr image, int type, int cx, int cy, int flags);
    [DllImport("user32")] public static extern int DestroyIcon(IntPtr icon);
    [DllImport("gdi32")] public static extern int GetObjectW(IntPtr handle, int size, void* buffer);
    [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int start, int lines, void* bits, BITMAPINFOHEADER* info, int usage);
    [DllImport("gdi32")] public static extern int GetBitmapBits(IntPtr bitmap, int size, void* bits);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr CreateBitmap(int width, int height, int planes, int bitsPerPixel, void* bits);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);
    [DllImport("user32")] public static extern int DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int cx, int cy, int step, IntPtr brush, int flags);
    [DllImport("gdi32")] public static extern int DeleteDC(IntPtr dc);
    [DllImport("gdi32")] public static extern int DeleteObject(IntPtr handle);
}
