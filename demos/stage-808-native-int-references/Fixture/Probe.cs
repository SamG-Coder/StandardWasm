namespace NativeIntRefs
{
    // Native addresses passed as `ref int`: Control.WmWindowPosChanging passes `ref pos->x` of a native WINDOWPOS* to
    // ActiveXUpdateBounds(ref int x, ref int y, ...), which reads and writes them (#232, @0x8b; Stage 808).
    public struct Position
    {
        public int X, Y, Width, Height, Flags;
    }

    public static class Probe
    {
        private static void Update(ref int x, ref int y, ref int width, ref int height, int flags)
        {
            if ((flags & 1) == 0) { x += 10; y -= 3; }
            width = width * 2 + y;
            height = x ^ width;
        }

        public static unsafe int StructFields()
        {
            Position position = new Position { X = 1, Y = 2, Width = 30, Height = 40, Flags = 0 };
            Position* pos = &position;
            Update(ref pos->X, ref pos->Y, ref pos->Width, ref pos->Height, pos->Flags);
            pos->Flags = 1;
            Update(ref pos->X, ref pos->Y, ref pos->Width, ref pos->Height, pos->Flags);
            return position.X + position.Y * 100 + position.Width * 10000 + position.Height;
        }

        public static unsafe int StackInts()
        {
            int* values = stackalloc int[4];
            for (int i = 0; i < 4; i++) values[i] = i * 5 - 3;
            Update(ref values[0], ref values[1], ref values[2], ref values[3], 0);
            return values[0] + values[1] * 7 + values[2] * 49 + values[3] * 343;
        }

        public static int ManagedInts()
        {
            var values = new int[] { 4, 5, 6, 7 };
            int local = 9;
            Update(ref values[0], ref local, ref values[2], ref values[3], 0);
            return values[0] + local * 7 + values[2] * 49 + values[3] * 343;
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { StructFields(), StackInts(), ManagedInts() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
