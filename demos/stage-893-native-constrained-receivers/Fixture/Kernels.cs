using System;

namespace NativeConstrainedReceivers
{
    // Value types with ToString overrides, as System.Drawing's RectangleF has.
    public struct Box
    {
        public int X, Y, Width, Height;
        public override string ToString() => "{X=" + X.ToString() + ",Width=" + Width.ToString() + "}";
    }

    public struct Extent
    {
        public int Left, Right;
        public int Area => Left * Right;
        public override string ToString() => "[" + Area.ToString() + "]";
    }

    // LinearGradientBrush(RectangleF rect, ...)'s shape: the parameter's address goes to native code (`&rect`), so it
    // lives in a native frame slot, and the argument check formats the same parameter through `constrained. T
    // callvirt ToString` (C#'s call of an override on a struct parameter).
    public static unsafe class Probe
    {
        static int* Seen;

        static int Check(Box box)
        {
            if (box.Width == 0) throw new ArgumentException(box.ToString());
            Seen = (int*)&box;
            return Seen[2] * 10 + Seen[0];
        }

        static int Check(Extent extent)
        {
            if (extent.Left == 0) throw new ArgumentException(extent.ToString());
            return ((int*)&extent)[1];
        }

        static int Message(Action action)
        {
            try { action(); }
            catch (ArgumentException e) { return e.Message.Length * 1000 + e.Message[e.Message.Length - 2]; }
            return -1;
        }

        // The override reads int fields through the slot: "{X=12,Width=0}".
        public static int FieldFormatting() => Message(() => Check(new Box { X = 12 }));

        // The override calls a getter on the same receiver: "[0]".
        public static int GetterFormatting() => Message(() => Check(new Extent { Right = 5 }));

        // The ordinary path: the native slot holds the argument.
        public static int Valid() => Check(new Box { X = 7, Width = 3 }) * 100 + Check(new Extent { Left = 2, Right = 9 });

        public static int All() => FieldFormatting() % 100000 + GetterFormatting() % 100000 * 3 + Valid() * 7;
    }
}
