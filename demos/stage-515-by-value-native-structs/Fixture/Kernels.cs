using System;
using System.Runtime.InteropServices;

namespace NativeStructWords
{
    public struct POINT { public int x, y; }

    public struct RECT { public int left, top, right, bottom; }

    // VarR8FromCy's result, through a struct pointer as PointInRect passes its RECT.
    // OLE Automation's CY (8 bytes) in the shapes a caller may declare it: each crosses as the same two words.
    public struct Currency { public long int64; }
    public struct CurrencyParts { public uint Lo; public int Hi; }
    public struct CurrencyHalves { public ushort a, b, c, d; }
    public struct CurrencyBytes { public byte b0, b1, b2, b3, b4, b5, b6, b7; }
    public struct Real { public double value; }
    public struct CurrencyNested { public CurrencyParts parts; }
    [StructLayout(LayoutKind.Explicit)]
    public struct CurrencyOverlay
    {
        [FieldOffset(0)] public uint Lo;
        [FieldOffset(4)] public int Hi;
    }
    // The CLR marshals a bool field as a 4-byte BOOL, so these bytes are not the managed ones.
    public struct CurrencyFlag { public bool flag; public int high; }

    // CsWin32's VARIANT (Windows.Win32.System.Variant), as WinForms declares it: a sequential wrapper
    // around an explicit union whose members are both nested structs.
    public unsafe struct VARIANT
    {
        public _Anonymous_e__Union Anonymous;

        [StructLayout(LayoutKind.Explicit)]
        public struct _Anonymous_e__Union
        {
            [FieldOffset(0)] public _Anonymous_e__Struct Anonymous;
            [FieldOffset(0)] public DECIMAL decVal;

            public struct _Anonymous_e__Struct
            {
                public ushort vt;
                public ushort wReserved1, wReserved2, wReserved3;
                public _Anonymous_e__Union Anonymous;

                [StructLayout(LayoutKind.Explicit)]
                public struct _Anonymous_e__Union
                {
                    [FieldOffset(0)] public long llVal;
                    [FieldOffset(0)] public int lVal;
                    [FieldOffset(0)] public double dblVal;
                    [FieldOffset(0)] public void* byref;
                    [FieldOffset(0)] public _BRECORD Anonymous;

                    public struct _BRECORD
                    {
                        public void* pvRecord;
                        public void* pRecInfo;
                    }
                }
            }
        }
    }

    public struct DECIMAL
    {
        public ushort wReserved;
        public byte scale, sign;
        public uint Hi32;
        public ulong Lo64;
    }

    internal static unsafe class Natives
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int PtInRect(RECT* rect, POINT point);

        [DllImport("oleaut32.dll", ExactSpelling = true)]
        internal static extern int VarR8FromCy(Currency value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromParts(CurrencyParts value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromHalves(CurrencyHalves value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromBytes(CurrencyBytes value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromReal(Real value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromNested(CurrencyNested value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromOverlay(CurrencyOverlay value, Real* result);
        [DllImport("oleaut32.dll", EntryPoint = "VarR8FromCy", ExactSpelling = true)]
        internal static extern int VarR8FromFlag(CurrencyFlag value, Real* result);

        [DllImport("oleaut32.dll", ExactSpelling = true)]
        internal static extern int VarCyCmp(Currency left, Currency right);

        [DllImport("uiautomationcore.dll", ExactSpelling = true)]
        internal static extern int UiaRaiseAutomationPropertyChangedEvent(void* provider, int id, VARIANT oldValue, VARIANT newValue);
    }

    // Each kernel returns an int that the x86 CLR computes from the real Windows entries.
    public static unsafe class Kernels
    {
        // 30,000,000,000 = 0x00000006_FC23AC00: a CY of 3,000,000 with both words in use.
        private const long Wide = 30000000000L;

        // POINT { x, y } is two words after the RECT pointer; the edges show which word is which.
        public static int PointInRect()
        {
            var rect = new RECT { left = 10, top = 20, right = 30, bottom = 40 };
            int bits = 0;
            bits |= Natives.PtInRect(&rect, new POINT { x = 10, y = 20 }) << 0;
            bits |= Natives.PtInRect(&rect, new POINT { x = 29, y = 39 }) << 1;
            bits |= Natives.PtInRect(&rect, new POINT { x = 30, y = 25 }) << 2;
            bits |= Natives.PtInRect(&rect, new POINT { x = 15, y = 40 }) << 3;
            bits |= Natives.PtInRect(&rect, new POINT { x = 25, y = 15 }) << 4;
            bits |= Natives.PtInRect(&rect, new POINT { x = 35, y = 30 }) << 5;
            bits |= Natives.PtInRect(&rect, default(POINT)) << 6;
            return bits;
        }

        public static int CurrencyLong()
        {
            var result = new Real();
            int status = Natives.VarR8FromCy(new Currency { int64 = Wide }, &result);
            return status + (int)result.value;
        }

        public static int CurrencyNegative()
        {
            var result = new Real();
            int status = Natives.VarR8FromCy(new Currency { int64 = -15000000000L }, &result);
            return status + (int)result.value;
        }

        public static int CurrencyWords()
        {
            var result = new Real();
            int status = Natives.VarR8FromParts(new CurrencyParts { Lo = 0xFC23AC00, Hi = 6 }, &result);
            return status + (int)result.value;
        }

        public static int CurrencyShorts()
        {
            var result = new Real();
            int status = Natives.VarR8FromHalves(new CurrencyHalves { a = 0xAC00, b = 0xFC23, c = 6, d = 0 }, &result);
            return status + (int)result.value;
        }

        public static int CurrencyOctets()
        {
            var result = new Real();
            var value = new CurrencyBytes { b0 = 0x00, b1 = 0xAC, b2 = 0x23, b3 = 0xFC, b4 = 0x06, b5 = 0, b6 = 0, b7 = 0 };
            int status = Natives.VarR8FromBytes(value, &result);
            return status + (int)result.value;
        }

        // The double's IEEE bits are the CY: 0x40C3880000000000 is 10000.0, read as 4,666,723,172,467,343,360 / 10^4.
        public static int CurrencyDoubleBits()
        {
            var result = new Real();
            int status = Natives.VarR8FromReal(new Real { value = 10000.0 }, &result);
            return status + (int)(result.value / 1e9);
        }

        public static int CurrencyNestedParts()
        {
            var result = new Real();
            var value = new CurrencyNested { parts = new CurrencyParts { Lo = 0xFC23AC00, Hi = 6 } };
            int status = Natives.VarR8FromNested(value, &result);
            return status + (int)result.value;
        }

        public static int CurrencyDefault()
        {
            var result = new Real { value = 1 };
            int status = Natives.VarR8FromCy(default(Currency), &result);
            return status + (int)result.value;
        }

        // VARCMP_LT 0, VARCMP_EQ 1, VARCMP_GT 2: signed 64-bit comparison of four words.
        public static int CurrencyCompare()
        {
            var small = new Currency { int64 = -15000000000L };
            var wide = new Currency { int64 = Wide };
            var low = new Currency { int64 = 0xFFFFFFFFL };
            return Natives.VarCyCmp(small, wide) + 3 * Natives.VarCyCmp(wide, small) + 9 * Natives.VarCyCmp(wide, wide) +
                27 * Natives.VarCyCmp(low, wide) + 81 * Natives.VarCyCmp(low, small);
        }

        public static int VariantSize() => sizeof(VARIANT);

        // WinForms' UiaRaiseAutomationPropertyChangedEvent(provider, id, VARIANT, VARIANT): two VT_EMPTY values
        // cross as four zero words each. A null provider is E_INVALIDARG on Windows.
        public static int VariantEmptyNoProvider() =>
            Natives.UiaRaiseAutomationPropertyChangedEvent(null, 30005, default(VARIANT), new VARIANT());

        // An explicit layout with represented members keeps its bytes in explicit slots (decision 0137), which the
        // word view does not read yet; it stays diagnosed.
        public static int RejectRepresentedExplicit()
        {
            var result = new Real();
            int status = Natives.VarR8FromOverlay(new CurrencyOverlay { Lo = 0xFC23AC00, Hi = 6 }, &result);
            return status + (int)result.value;
        }

        // The CLR passes a BOOL where the managed struct has a byte; the compiler must diagnose it.
        public static int RejectBooleanField()
        {
            var result = new Real();
            int status = Natives.VarR8FromFlag(new CurrencyFlag { flag = true, high = 0 }, &result);
            return status + (int)result.value;
        }

        // A VARIANT with contents (VT_I4) has unrepresented members (decision 0137): writing them is diagnosed,
        // so a non-empty VARIANT never crosses as zero words.
        public static int RejectVariantWithValue()
        {
            var value = new VARIANT();
            value.Anonymous.Anonymous.vt = 3;
            value.Anonymous.Anonymous.Anonymous.lVal = 7;
            return Natives.UiaRaiseAutomationPropertyChangedEvent(null, 30005, value, value);
        }
    }
}
