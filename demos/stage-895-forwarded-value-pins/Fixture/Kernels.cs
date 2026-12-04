using System;
using System.Runtime.InteropServices;

// CsWin32's declarations as System.Windows.Forms.Primitives and System.Private.Windows.Core have them.
namespace Windows.Win32.Foundation
{
    public readonly struct HRESULT { public readonly int Value; public HRESULT(int value) => Value = value; }
    public readonly partial struct COLORREF : IEquatable<COLORREF>
    {
        public readonly uint Value;
        public COLORREF(uint value) => Value = value;
        public bool Equals(COLORREF other) => Value == other.Value;
        public override bool Equals(object obj) => obj is COLORREF other && Equals(other);
        public override int GetHashCode() => (int)Value;
    }
}
namespace Windows.Win32.UI.Controls
{
    public unsafe readonly struct HTHEME { public readonly void* Value; public HTHEME(void* value) => Value = value; }
    // A uint enum, while the extern below takes its value as int (as CsWin32 generates for GetThemeColor).
    public enum THEME_PROPERTY_SYMBOL_ID : uint { TMT_BORDERCOLOR = 3801, TMT_TEXTCOLOR = 3803, TMT_GLOWCOLOR = 3816 }
}

namespace ForwardedValuePins
{
    using Windows.Win32.Foundation;
    using Windows.Win32.UI.Controls;

    public static unsafe class PInvoke
    {
        // The friendly overload: pin the out parameter, call the pointer overload.
        public static HRESULT GetThemeColor(HTHEME hTheme, int iPartId, int iStateId, THEME_PROPERTY_SYMBOL_ID iPropId, out COLORREF pColor)
        {
            fixed (COLORREF* pColorLocal = &pColor)
                return GetThemeColor(hTheme, iPartId, iStateId, iPropId, pColorLocal);
        }

        // The pointer overload: a plain forwarder (no SetLastError) to a local extern that takes the enum as int.
        public static HRESULT GetThemeColor(HTHEME hTheme, int iPartId, int iStateId, THEME_PROPERTY_SYMBOL_ID iPropId, COLORREF* pColor)
        {
            return LocalExternFunction(hTheme, iPartId, iStateId, (int)iPropId, pColor);

            [DllImport("UxTheme.dll", EntryPoint = "GetThemeColor", ExactSpelling = true)]
            static extern HRESULT LocalExternFunction(HTHEME hTheme, int iPartId, int iStateId, int iPropId, COLORREF* pColor);
        }

        [DllImport("UxTheme.dll", ExactSpelling = true)]
        public static extern HTHEME OpenThemeData(IntPtr hwnd, char* classList);

        [DllImport("UxTheme.dll", ExactSpelling = true)]
        public static extern HRESULT CloseThemeData(HTHEME hTheme);
    }

    public static unsafe class Probe
    {
        const int BP_PUSHBUTTON = 1, PBS_NORMAL = 1, PBS_DISABLED = 4;

        static int Color(int part, int state, THEME_PROPERTY_SYMBOL_ID property)
        {
            HTHEME theme;
            fixed (char* name = "BUTTON") theme = PInvoke.OpenThemeData(IntPtr.Zero, name);
            if (theme.Value == null) return -1;
            HRESULT hr = PInvoke.GetThemeColor(theme, part, state, property, out COLORREF color);
            PInvoke.CloseThemeData(theme);
            return hr.Value == 0 ? (int)(color.Value & 0xffffff) : hr.Value;
        }

        // TMT_TEXTCOLOR of a normal and a disabled push button: the pinned COLORREF the native call writes.
        public static int ButtonText() => Color(BP_PUSHBUTTON, PBS_NORMAL, THEME_PROPERTY_SYMBOL_ID.TMT_TEXTCOLOR) ^
            Color(BP_PUSHBUTTON, PBS_DISABLED, THEME_PROPERTY_SYMBOL_ID.TMT_TEXTCOLOR) * 3;

        public static int ButtonBorder() => Color(BP_PUSHBUTTON, PBS_NORMAL, THEME_PROPERTY_SYMBOL_ID.TMT_BORDERCOLOR);

        // A property the part doesn't define: the HRESULT, and the out value left as default.
        public static int MissingProperty() => Color(BP_PUSHBUTTON, PBS_NORMAL, THEME_PROPERTY_SYMBOL_ID.TMT_GLOWCOLOR);

        public static int All() => ButtonText() ^ ButtonBorder() * 7 ^ MissingProperty() * 13;
    }
}
