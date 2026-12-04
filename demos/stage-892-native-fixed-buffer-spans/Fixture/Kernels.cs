using System;
using System.Runtime.InteropServices;

// CsWin32's LOGFONTW, as System.Private.Windows.Core declares it: the face name is `__char_32`, a C# fixed buffer whose
// AsSpan() is MemoryMarshal.CreateSpan(ref Value[0], 32), read and written through CsWin32's span helpers.
namespace Windows.Win32.Graphics.Gdi
{
    public unsafe partial struct __char_32
    {
        public fixed char Value[32];
        public Span<char> AsSpan() => MemoryMarshal.CreateSpan(ref Value[0], 32);
    }

    public partial struct LOGFONTW
    {
        public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
        public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet, lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;
        public __char_32 lfFaceName;

        public ReadOnlySpan<char> FaceName
        {
            get => SpanHelpers.SliceAtFirstNull(lfFaceName.AsSpan());
            set => SpanHelpers.CopyAndTerminate(value, lfFaceName.AsSpan());
        }
    }

    public static class SpanHelpers
    {
        public static Span<char> SliceAtFirstNull(Span<char> span)
        {
            int index = span.IndexOf('\0');
            return index < 0 ? span : span.Slice(0, index);
        }

        // CsWin32's form: truncate to leave room for the terminator, copy, terminate.
        public static void CopyAndTerminate(ReadOnlySpan<char> source, Span<char> destination)
        {
            if (source.Length >= destination.Length) source = source.Slice(0, destination.Length - 1);
            source.CopyTo(destination);
            destination[source.Length] = '\0';
        }
    }
}

namespace NativeFixedBufferSpans
{
    using Windows.Win32.Graphics.Gdi;

    public static unsafe class Probe
    {
        [DllImport("GDI32.dll", ExactSpelling = true)]
        static extern nint CreateFontIndirectW(LOGFONTW* font);

        [DllImport("GDI32.dll", ExactSpelling = true)]
        static extern int DeleteObject(nint handle);

        // The face name as the native struct holds it: its length up to the terminator times 1000, plus a checksum of the
        // UTF-16 units (modulo 1000), read through a plain char pointer.
        static int Stored(LOGFONTW* font)
        {
            char* face = (char*)&font->lfFaceName;
            int length = 0, sum = 0;
            while (length < 32 && face[length] != '\0') sum += face[length++];
            return length * 1000 + sum % 1000;
        }

        // A font from the struct, then freed: 1 for a handle, 2 more when DeleteObject succeeds.
        static int Font(LOGFONTW* font)
        {
            nint handle = CreateFontIndirectW(font);
            return handle == 0 ? 0 : 1 + (DeleteObject(handle) != 0 ? 2 : 0);
        }

        // The fixed buffer's span through a pointer receiver (`p->lfFaceName.AsSpan()`): writes land in the struct.
        public static int PointerReceiver()
        {
            LOGFONTW font = default;
            LOGFONTW* p = &font;
            p->lfHeight = -12;
            Span<char> face = p->lfFaceName.AsSpan();
            "Tahoma".AsSpan().CopyTo(face);
            face[6] = '\0';
            return Stored(p) * 10 + Font(p) + face.Length * 100000;
        }

        // `font.FaceName = name` on a local whose address also goes to CreateFontIndirect: the setter's span is the
        // local's own buffer, so the native call sees the name.
        public static int LocalReceiver()
        {
            LOGFONTW font = default;
            font.lfHeight = -12;
            font.FaceName = "Segoe UI".AsSpan();
            return Stored(&font) * 10 + Font(&font);
        }

        // FontCache.Data.FromFont's order: read the name back as a span, replace it when empty, then the native call.
        public static int SpanThenAddress()
        {
            LOGFONTW font = default;
            font.FaceName = "".AsSpan();
            ReadOnlySpan<char> face = font.FaceName;
            int before = face.Length;
            if (face.IsEmpty) font.FaceName = "Microsoft Sans Serif".AsSpan();
            return before * 100000 + Stored(&font) * 10 + Font(&font);
        }

        // A 40-character name keeps 31 characters and the terminator; the getter reads exactly those back.
        public static int Truncated()
        {
            LOGFONTW font = default;
            font.FaceName = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmn".AsSpan();
            ReadOnlySpan<char> face = font.FaceName;
            return face.Length * 1000 + face[30] + (Stored(&font) / 1000 == 31 ? 1000000 : 0);
        }

        public static int All() => (PointerReceiver() % 1000) + (LocalReceiver() % 1000) * 1000 + SpanThenAddress() % 7 * 1000000 +
            (Truncated() == 1031101 ? 100000000 : 0);
    }
}
