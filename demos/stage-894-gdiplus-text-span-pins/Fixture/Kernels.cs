using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

// CsWin32's string wrapper, as System.Drawing.Common's GDI+ declarations take the text: `char*` converts implicitly.
namespace Windows.Win32.Foundation
{
    public unsafe readonly struct PCWSTR
    {
        public readonly char* Value;
        public PCWSTR(char* value) => Value = value;
        public static implicit operator PCWSTR(char* value) => new PCWSTR(value);
    }
}

namespace GdiFixture
{
    using Windows.Win32.Foundation;

    public struct RectF { public float X, Y, Width, Height; }

    // Stage 894 (lane D, #232): System.Drawing.Common's three text methods, reproduced with their exact shapes. Each pins a
    // ReadOnlySpan<char> parameter (`fixed (char* c = text)`: ldarga; call GetPinnableReference) and passes it to a
    // GDI+ string input: Graphics.MeasureStringInternal (GdipMeasureString, with its two pinned out ints),
    // Graphics.DrawStringInternal (GdipDrawString) and FontFamily.CreateFontFamily (GdipCreateFontFamilyFromName). Every
    // kernel draws into a 32-bpp memory DC (no window) and mixes the GetDIBits pixel hash into its result.
    public static unsafe class Kernels
    {
        [DllImport("gdiplus")] static extern int GdipCreateFontFamilyFromName(PCWSTR name, IntPtr collection, IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipDeleteFontFamily(IntPtr family);
        [DllImport("gdiplus")] static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, IntPtr* font);
        [DllImport("gdiplus")] static extern int GdipDeleteFont(IntPtr font);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericDefault(IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipMeasureString(IntPtr graphics, PCWSTR text, int length, IntPtr font, RectF* layout,
            IntPtr format, RectF* box, int* codepointsFitted, int* linesFilled);
        [DllImport("gdiplus")] static extern int GdipDrawString(IntPtr graphics, PCWSTR text, int length, IntPtr font, RectF* layout,
            IntPtr format, IntPtr brush);

        // FontFamily.CreateFontFamily's pin.
        static int CreateFontFamily(ReadOnlySpan<char> name, out IntPtr family)
        {
            IntPtr created = IntPtr.Zero, collection = IntPtr.Zero; // the installed collection, as a local in System.Drawing
            int status;
            fixed (char* n = name) status = GdipCreateFontFamilyFromName(n, collection, &created);
            family = created;
            return status;
        }

        // Graphics.MeasureStringInternal's pins: the text and both out counts.
        static int MeasureStringInternal(IntPtr graphics, ReadOnlySpan<char> text, IntPtr font, RectF layoutArea, IntPtr format,
            out RectF boundingBox, out int charactersFitted, out int linesFilled)
        {
            boundingBox = default;
            if (text.IsEmpty) { charactersFitted = 0; linesFilled = 0; return -1; }
            RectF box = default;
            int status;
            fixed (char* c = text)
            fixed (int* pCharactersFitted = &charactersFitted)
            fixed (int* pLinesFilled = &linesFilled)
                status = GdipMeasureString(graphics, c, text.Length, font, &layoutArea, format, &box, pCharactersFitted, pLinesFilled);
            boundingBox = box;
            return status;
        }

        // Graphics.DrawStringInternal's pin.
        static int DrawStringInternal(IntPtr graphics, ReadOnlySpan<char> text, IntPtr font, RectF layoutRectangle, IntPtr format, IntPtr brush)
        {
            if (text.IsEmpty) return -1;
            fixed (char* c = text) return GdipDrawString(graphics, c, text.Length, font, &layoutRectangle, format, brush);
        }

        static IntPtr Font(IntPtr family)
        {
            IntPtr font = IntPtr.Zero;
            GdipCreateFont(family, 12, 0, 2, &font);
            return font;
        }

        static IntPtr Format()
        {
            IntPtr format = IntPtr.Zero;
            GdipStringFormatGetGenericDefault(&format);
            return format;
        }

        static long Finish(IntPtr g, long result)
        {
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        public static long FamilyFromSpan()
        {
            long result = Start();
            IntPtr g = Open(64, 16, 0xffffff);
            result = Mix(result, CreateFontFamily("Tahoma".AsSpan(), out IntPtr family));
            result = Mix(result, family != IntPtr.Zero ? 1 : 0);
            // A prefix of the name: GdipCreateFontFamilyFromName reads a NUL-terminated string, so on the CLR it reads on
            // past the view to the string's own end and finds "Segoe UI" (the copy runs to the owner's end, ToOwnerEnd).
            result = Mix(result, CreateFontFamily("Segoe UI".AsSpan(0, 5), out IntPtr segoe));
            result = Mix(result, GdipDeleteFontFamily(segoe));
            result = Mix(result, GdipDeleteFontFamily(family));
            return Finish(g, result);
        }

        public static long MeasureFromSpan()
        {
            long result = Start();
            IntPtr g = Open(160, 32, 0xffffff);
            CreateFontFamily("Tahoma".AsSpan(), out IntPtr family);
            IntPtr font = Font(family), format = Format();
            var layout = new RectF { X = 2, Y = 3, Width = 150, Height = 26 };
            result = Mix(result, MeasureStringInternal(g, "Label".AsSpan(), font, layout, format, out RectF box, out int fitted, out int lines));
            result = Mix(result, Bits(box.Width));
            result = Mix(result, Bits(box.Height));
            result = Mix(result, fitted * 100 + lines);
            result = Mix(result, MeasureStringInternal(g, default, font, layout, format, out box, out fitted, out lines));
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        public static long DrawFromSpan()
        {
            long result = Start();
            IntPtr g = Open(160, 32, 0xffffff);
            CreateFontFamily("Tahoma".AsSpan(), out IntPtr family);
            IntPtr font = Font(family), format = Format();
            IntPtr* brush = stackalloc IntPtr[1];
            GdipCreateSolidFill(unchecked((int)0xff000000), brush);
            var layout = new RectF { X = 2, Y = 3, Width = 150, Height = 26 };
            result = Mix(result, DrawStringInternal(g, "OK Cancel Apply".AsSpan(0, 9), font, layout, format, brush[0]));
            GdipDeleteBrush(brush[0]);
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }
    }
}
