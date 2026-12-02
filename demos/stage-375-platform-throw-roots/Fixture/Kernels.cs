using System;

namespace PlatformThrowRoots
{
    // An instantiated finalizable type turns on finalizer tracking (decision 0104), so methods
    // that may reach a collection publish their managed roots (decision 0106).
    public sealed class Tracked
    {
        public readonly int Value;
        public Tracked(int value) { Value = value; }
        ~Tracked() { }
    }

    public abstract class Shape { public abstract int Sides(int scale); }
    public sealed class Square : Shape { public override int Sides(int scale) => 4 * scale; }

    public static class Kernels
    {
        // Each guard ends its body with `newobj <platform exception>; throw`, which the compiler
        // lowers to a fixed typed throw (decision 0104). Guards that call GC.Collect keep a root
        // frame (decision 0106) with a reference live across the collection. RequireSides
        // devirtualizes its call, so it is the control that publishes no roots.
        private static int RequireSides(Shape shape, int scale)
        {
            if (shape != null) return shape.Sides(scale);
            throw new ArgumentNullException(nameof(shape));
        }

        private static int RequireIndex(Tracked owner, int index)
        {
            if (index >= 0 && index < owner.Value)
            {
                int before = owner.Value;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                // owner must survive the collection: it is read after the call.
                return before * 10 + owner.Value + index;
            }
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        private static int RequireText(string text, Tracked owner)
        {
            if (text.Length > 0)
            {
                GC.Collect();
                return text.Length + owner.Value;
            }
            throw new ArgumentException("The text is empty.", nameof(text));
        }

        // The shape of System.Value.ThrowInvalidCast in the WinForms closure: a cast guard whose
        // last instruction is a lowered InvalidCastException throw.
        private static int RequireShape(object value)
        {
            Shape shape = value as Shape;
            if (shape != null)
            {
                GC.Collect();
                return shape.Sides(1);
            }
            throw new InvalidCastException("The value is not a shape.");
        }

        // Tracked's constructor cannot collect, so decision 0106 enters no root frame around this
        // newobj. The allocation must then not publish into one: before the fix it wrote root
        // slot -1 and trapped. t is still a root across the collection that follows.
        public static int AllocationAcrossCollection()
        {
            var t = new Tracked(4);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return t.Value; // 4
        }

        public static int SidesThroughGuard()
        {
            var keep = new Tracked(3);
            int result = RequireSides(new Square(), keep.Value);
            GC.KeepAlive(keep);
            return result; // 12
        }

        public static int NullShapeCaught()
        {
            try { return RequireSides(null, 1); }
            catch (ArgumentNullException) { return 7; }
        }

        public static int IndexAcrossCollection() => RequireIndex(new Tracked(4), 2); // 46

        public static int IndexOutOfRangeCaught()
        {
            var owner = new Tracked(4);
            try { return RequireIndex(owner, 9); }
            catch (ArgumentOutOfRangeException) { return 100 + owner.Value; } // 104
        }

        public static int TextGuard()
        {
            var owner = new Tracked(5);
            int total = RequireText("abc", owner);
            try { total += RequireText("", owner); }
            catch (ArgumentException) { total += 1000; }
            return total; // 1008
        }

        public static int CastGuard()
        {
            int total = RequireShape(new Square());
            try { total += RequireShape("not a shape"); }
            catch (InvalidCastException) { total += 2000; }
            return total; // 2004
        }
    }
}
