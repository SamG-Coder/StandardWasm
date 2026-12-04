using System;

namespace BoxedEnumConversions
{
    public enum Color { Red = 1, Green = 2, Blue = 300 }
    public enum Tiny : byte { A = 7, B = 200 }
    public enum Wide : long { Big = 5_000_000_000 }
    public enum Negative : sbyte { Minus = -3 }
    public enum Unsigned : uint { Top = 4_000_000_000 }

    [Flags]
    public enum Anchor : short { None = 0, Top = 1, Bottom = 2, Left = 4 }

    // Convert.ToX(object) and Convert.GetTypeCode(object) reach a boxed enum through IConvertible, as WinForms' converters
    // and AppContext switch reads do. System.Enum implements each of these members as the underlying value's own.
    public static class Kernels
    {
        public static int Int32FromEnums() =>
            Convert.ToInt32(Color.Blue) + Convert.ToInt32(Tiny.B) * 1000 + Convert.ToInt32(Negative.Minus) * 1_000_000;

        public static int Int64FromWide() => (int)(Convert.ToInt64(Wide.Big) / 1000) + (int)(Convert.ToInt64(Unsigned.Top) / 1_000_000);

        public static int FlagsCombination() => Convert.ToInt16(Anchor.Top | Anchor.Left) * 10 + Convert.ToInt32(Anchor.None);

        public static int OverflowChecked()
        {
            int result = 0;
            try { result += Convert.ToByte(Color.Blue); } catch (OverflowException) { result += 1; }
            try { result += Convert.ToInt32(Unsigned.Top); } catch (OverflowException) { result += 10; }
            try { result += Convert.ToUInt16(Negative.Minus); } catch (OverflowException) { result += 100; }
            return result;
        }

        public static int TypeCodes() =>
            (int)Convert.GetTypeCode(Color.Red) * 10000 + (int)Convert.GetTypeCode(Tiny.A) * 100 + (int)Convert.GetTypeCode(Wide.Big);

        public static int OtherConversions() =>
            (Convert.ToBoolean(Color.Red) ? 1 : 0) + (Convert.ToBoolean(Anchor.None) ? 10 : 0) + (int)(Convert.ToDouble(Tiny.B) * 100) +
            Convert.ToChar(Tiny.A) * 1000;

        // Primitive and string receivers at the same IConvertible sites keep their own bodies.
        public static int PrimitivesAndStringsUnchanged() => Convert.ToInt32((object)41) + Convert.ToInt32((object)(short)-2) * 100;
    }
}
