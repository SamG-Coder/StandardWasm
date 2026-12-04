using System;

namespace CovariantArrayTests
{
    public interface INamed { string Name { get; } }
    public class Node : INamed { public string Name { get; set; } }

    // `x as E[]` / `(E[])x` for an unsealed reference element E. #232 startup row #2671: Array.IndexOf(Array, object, int,
    // int) starts with `array as object[]`, and ArrayList.IndexOf passes its object[] store.
    public static class Kernels
    {
        private static object Box(int which) =>
            which == 0 ? new object[] { "a", 1 } : which == 1 ? (object)"text" : which == 2 ? null : new Node[] { new Node { Name = "n" } };

        public static int ObjectArrayTest()
        {
            object[] hit = Box(0) as object[];
            object[] text = Box(1) as object[];
            object[] none = Box(2) as object[];
            return (hit != null ? hit.Length * 100 : 0) + (text == null ? 10 : 0) + (none == null ? 1 : 0);
        }

        public static int NodeArrayCast()
        {
            Node[] nodes = (Node[])Box(3);
            INamed[] none = Box(1) as INamed[];
            return nodes[0].Name.Length * 10 + (none == null ? 1 : 0);
        }

        public static int CastNonArray()
        {
            try { object[] bad = (object[])Box(1); return bad.Length; }
            catch (InvalidCastException) { return -3; }
        }

        public static int CastNull() => (object[])Box(2) == null ? 4 : 0;

        // Array.IndexOf(Array, object, int, int) over an object[], as ArrayList.IndexOf calls it with its own store.
        public static int IndexOfObjects()
        {
            Array items = new object[] { "x", "y", "z", null };
            return Array.IndexOf(items, "z") * 100 + Array.IndexOf(items, null, 1, 3) * 10 + (Array.IndexOf(items, "w") + 2);
        }
    }
}
