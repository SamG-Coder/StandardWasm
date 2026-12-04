namespace NativeFrameReceivers
{
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly Size Size => new Size(Right - Left, Bottom - Top);
        public void Inflate(int by) { Left -= by; Right += by; }
    }

    public readonly struct Size
    {
        public readonly int Width, Height;
        public Size(int width, int height) { Width = width; Height = height; }
    }

    // WinForms' TextExtensions.MeasureText (startup row on #232): `RECT rect = ...; DrawTextEx(..., &rect, ...);
    // return rect.Size;`. The local's address escapes as a pointer, so it lives in a native frame slot, and an
    // instance member is then called on it (ldloca; call RECT::get_Size).
    public static unsafe class Probe
    {
        private static void Fill(Rect* rect) { rect->Left = 5; rect->Top = 2; rect->Right = 30; rect->Bottom = 12; }

        public static int ReadOnlyMembers()
        {
            Rect rect = default;
            Fill(&rect);
            Size size = rect.Size;
            return rect.Width * 1000 + size.Width * 10 + size.Height;
        }

        // A mutating instance method on the same native local: its writes reach the slot.
        public static int MutatingMember()
        {
            Rect rect = default;
            Fill(&rect);
            rect.Inflate(3);
            return rect.Left * 1000 + rect.Right;
        }
    }
}
