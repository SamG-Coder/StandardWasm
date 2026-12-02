namespace NativeNestedFields
{
    public struct Inner { public int a, b; }
    public struct Plain { public int x; public Inner r; }

    // The shape of a Win32 struct with a nested RECT and an inline buffer (PAINTSTRUCT).
    public unsafe struct Buffered
    {
        public int x;
        public Inner r;
        public fixed byte reserved[4];
    }

    public sealed class Holder { public Plain value; }

    // Each static is addressed with ldsflda below, so it lives in linear memory and every
    // `plain.r.a` is `ldsflda plain; ldflda r; ldfld a` through a native address (decision 0071).
    public static class Kernels
    {
        private static Plain plain;
        private static Buffered buffered;

        private static Plain Make()
        {
            Plain local = default;
            local.x = 1;
            local.r.a = 5;
            local.r.b = 6;
            return local;
        }

        private static int Score(Plain p) => p.x * 100 + p.r.a * 10 + p.r.b;

        // #356 as reported: main returned 100.
        public static int StaticCopy()
        {
            Plain local = default;
            local.x = 1;
            local.r.a = 5;
            local.r.b = 6;
            plain = local;
            return plain.x * 100 + plain.r.a * 10 + plain.r.b; // 156
        }

        // The same with a fixed buffer after the nested struct: main returned 100.
        public static int BufferedCopy()
        {
            Buffered local = default;
            local.x = 1;
            local.r.a = 5;
            local.r.b = 6;
            buffered = local;
            return buffered.x * 100 + buffered.r.a * 10 + buffered.r.b; // 156
        }

        // A whole nested struct stored through the static's address: main emitted an invalid module.
        public static int StoreNestedThroughStatic()
        {
            plain = default;
            plain.x = 1;
            plain.r = new Inner { a = 5, b = 6 };
            return plain.x * 100 + plain.r.a * 10 + plain.r.b; // 156
        }

        // The nested struct read whole through the static's address.
        public static int ReadWholeNested()
        {
            plain = Make();
            Inner r = plain.r;
            return r.a * 10 + r.b; // 56
        }

        // Nested field writes through the address (worked on main): a control.
        public static int NestedWritesThroughStatic()
        {
            plain = default;
            plain.x = 1;
            plain.r.a = 5;
            plain.r.b = 6;
            return Score(plain); // 156
        }

        // Managed receivers (worked on main): controls for the unchanged fold.
        public static int InstanceCopy()
        {
            var holder = new Holder();
            holder.value = Make();
            return holder.value.x * 100 + holder.value.r.a * 10 + holder.value.r.b; // 156
        }

        public static int ArrayCopy()
        {
            var array = new Plain[2];
            array[1] = Make();
            return array[1].x * 100 + array[1].r.a * 10 + array[1].r.b; // 156
        }
    }
}
