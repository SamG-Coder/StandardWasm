using System;
using System.Drawing;

namespace DirectValueVirtualCalls
{
    public struct Extent : IEquatable<Extent>
    {
        public int Width, Height;

        public bool Equals(Extent other) => Width == other.Width && Height == other.Height;
        public override bool Equals(object obj) => obj is Extent other && Equals(other);
        public override int GetHashCode() => Width * 31 + Height;
        public override string ToString() => Width + "x" + Height;
    }

    public sealed class Holder
    {
        public Extent Value;
    }

    // Stage 692 (#329 lane C3b): `call` (not callvirt) to a value type's virtual method on a managed receiver address.
    // C# emits it for `v.Equals(o)` on a struct implementing IEquatable<T> and for overridden ToString/GetHashCode;
    // WinForms does `value.Equals(MinimumSize)` on System.Drawing.Size and `value.Equals(Color.Empty)` on Color in its
    // property setters. A direct call never dispatches, so the body takes the value receiver, as it does for a
    // constrained call to the same method.
    public static class Kernels
    {
        static bool SameExtent(Extent value, Extent other) => value.Equals(other);
        static bool SameSize(Size value, Size other) => value.Equals(other);
        static bool IsEmptyColor(Color value) => value.Equals(Color.Empty);
        static bool Constrained<T>(T a, T b) where T : IEquatable<T> => a.Equals(b);

        static Extent Make(int width, int height)
        {
            Extent extent = default;
            extent.Width = width;
            extent.Height = height;
            return extent;
        }

        public static int ParameterReceiver() => (SameExtent(Make(2, 3), Make(2, 3)) ? 10 : 0) + (SameExtent(Make(2, 3), Make(3, 2)) ? 1 : 0);

        public static int LocalReceiver()
        {
            Extent a = Make(4, 5), b = Make(4, 5);
            return (a.Equals(b) ? 10 : 0) + (a.GetHashCode() == 4 * 31 + 5 ? 1 : 0);
        }

        public static int FieldReceiver()
        {
            var holder = new Holder { Value = Make(1, 1) };
            return holder.Value.Equals(Make(1, 1)) ? 1 : 0;
        }

        public static int DirectAndConstrainedShareBody()
        {
            Extent a = Make(6, 7), b = Make(6, 7);
            return (a.Equals(b) ? 10 : 0) + (Constrained(a, b) ? 1 : 0);
        }

        public static int OverriddenToString() => Make(8, 9).ToString() == "8x9" ? 1 : 0;

        public static int DrawingSize() => (SameSize(new Size(2, 3), new Size(2, 3)) ? 10 : 0) + (SameSize(new Size(2, 3), new Size(2, 4)) ? 1 : 0);

        public static int DrawingColor() => IsEmptyColor(Color.Empty) ? 1 : 0;
    }
}
