using System;

namespace DescriptorToString
{
    // Exception.GetClassName (CoreLib): `ldarg.0; call Exception::GetType; callvirt Object::ToString`.
    // Exception.GetType returns the System.Type class, so once the program widens descriptors to that
    // class (decision 0110) the call is a virtual dispatch on a Type receiver. The CLR selects
    // RuntimeType.ToString, the type's display text.
    public sealed class Widget { }

    public static class Outer
    {
        public sealed class Inner { }
    }

    public static class Kernels
    {
        // A descriptor stored to a Type-typed static field is one of decision 0110's widenings.
        private static Type s_last;
        private static Type s_nested, s_array, s_text;

        // Folds a string into a number the runner can compare: length, then every character by position.
        private static long Text(string text)
        {
            long hash = text.Length;
            for (int i = 0; i < text.Length; i++) hash = (hash * 31 + text[i] * (i + 1)) % 1000000007;
            return hash;
        }

        private static long Describe(Type type) => Text(type.ToString());

        public static long StaticFieldType()
        {
            s_last = new Widget().GetType();
            return Text(s_last.ToString());
        }

        public static long NestedArrayAndCoreTypes()
        {
            s_nested = typeof(Outer.Inner);
            s_array = typeof(int[]);
            s_text = typeof(string);
            return ((Describe(s_nested) * 7 + Describe(s_array)) * 7 + Describe(s_text)) % 1000000007;
        }

        // The census site itself: Exception's own GetType, then ToString on the Type.
        public static long ExceptionClassName()
        {
            Exception error = new InvalidOperationException();
            s_last = error.GetType();
            return Text(error.GetType().ToString()) * 3 + Text(s_last.ToString());
        }

        // A null Type receiver raises NullReferenceException at the callvirt.
        public static int NullTypeReceiver()
        {
            s_last = null;
            try { return s_last.ToString().Length; }
            catch (NullReferenceException) { return -1; }
        }

        // ToString through an object-typed view of the same descriptor (root dispatch, decision 0053).
        public static long ObjectView()
        {
            s_last = typeof(Widget);
            object view = s_last;
            return Text(view.ToString()) + Text(s_last.ToString()) * 2;
        }
    }
}
