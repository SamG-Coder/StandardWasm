using System.Numerics;

namespace FloatLocations
{
    public struct Sizes
    {
        public float Width, Height;
        public double Scale;
        public int Count;
    }

    public sealed class Holder
    {
        public float Value;
        public Sizes Inner;
    }

    // Stage 635 (#329 lane C3b): managed float& and double& locations. System.Drawing's NumericsExtensions.Translate
    // updates `ref Matrix3x2` fields in place (`ldarg.0; ldflda M31; dup; ldind.r4; ...; stind.r4`), and drawing code
    // passes float locals by `out`/`ref`. Every result is an exact binary fraction, so the CLR's and JavaScript's
    // decimal renderings agree.
    public static class Kernels
    {
        static void Grow(ref Sizes s, float by)
        {
            s.Width += s.Height * by;
            s.Height -= by;
            s.Scale *= 2.5;
        }

        // NumericsExtensions.Translate's body (prepend a translation).
        static void Translate(ref Matrix3x2 matrix, Vector2 offset)
        {
            matrix.M31 += (matrix.M11 * offset.X) + (matrix.M21 * offset.Y);
            matrix.M32 += (matrix.M12 * offset.X) + (matrix.M22 * offset.Y);
        }

        static void Half(out float value, float from) => value = from / 2;
        static void Twice(ref double value) => value *= 2;
        static void Bump(ref float value) => value += 0.25f;

        public static float RefStructFloats()
        {
            var s = new Sizes { Width = 1.5f, Height = 4f, Scale = 0.5 };
            Grow(ref s, 0.5f);
            return s.Width * 100 + s.Height;
        }

        public static double RefStructDouble()
        {
            var s = new Sizes { Scale = 0.75 };
            Grow(ref s, 1);
            return s.Scale;
        }

        public static float MatrixTranslate()
        {
            // Built field by field: Matrix3x2's and Vector2's constructors use CoreLib SIMD helpers, a separate stop.
            var m = default(Matrix3x2);
            m.M11 = 2; m.M22 = 3; m.M31 = 10; m.M32 = 20; m.M21 = 0.5f;
            var offset = default(Vector2);
            offset.X = 1.5f; offset.Y = -2;
            Translate(ref m, offset);
            return m.M31 * 1000 + m.M32;
        }

        public static float OutFloatLocal()
        {
            float value;
            Half(out value, 7);
            return value;
        }

        public static double RefDoubleLocal()
        {
            double value = 1.125;
            Twice(ref value);
            Twice(ref value);
            return value;
        }

        public static float RefFloatParameter() => BumpParameter(1.5f);

        static float BumpParameter(float parameter)
        {
            Bump(ref parameter);
            return parameter;
        }

        public static float RefFloatLocalAliases()
        {
            float value = 1;
            Bump(ref value);
            value *= 2;
            Bump(ref value);
            return value * 4;
        }

        public static float RefStructInClass()
        {
            var holder = new Holder();
            holder.Inner.Height = 2;
            Grow(ref holder.Inner, 1);
            return holder.Inner.Width * 10 + holder.Inner.Height;
        }

        // A float field of a class has no managed location yet: diagnosed (-2), never approximated.
        public static float RejectClassFloatField()
        {
            var holder = new Holder { Value = 3 };
            Bump(ref holder.Value);
            return holder.Value;
        }
    }
}
