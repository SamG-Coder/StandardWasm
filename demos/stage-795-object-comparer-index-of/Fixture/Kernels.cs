using System;
using System.Collections.Generic;

namespace ObjectComparerIndexOf
{
    // Classes without IEquatable<T>: EqualityComparer<T>.Default is ObjectEqualityComparer<T>.
    public class Node { public int Id; public Node(int id) { Id = id; } }

    public sealed class Key
    {
        public int Id;
        public Key(int id) { Id = id; }
        public override bool Equals(object obj) => obj is Key other && other.Id == Id;
        public override int GetHashCode() => Id;
    }

    // ObjectEqualityComparer<T>.IndexOf (#232 startup row #2672), reached from Array.IndexOf<T> and List<T>.IndexOf.
    public static class Kernels
    {
        public static int NodeIndexOf()
        {
            var a = new Node(1); var b = new Node(2); var c = new Node(3);
            var nodes = new[] { a, b, c, b };
            return Array.IndexOf(nodes, b) * 100 + Array.IndexOf(nodes, b, 2) * 10 + (Array.IndexOf(nodes, new Node(2)) + 2);
        }

        public static int ListIndexOf()
        {
            var list = new List<Node> { new Node(5), null, new Node(6) };
            return list.IndexOf(null) * 10 + list.IndexOf(list[2]);
        }

        public static int OverriddenEquals()
        {
            var keys = new[] { new Key(4), new Key(9) };
            return Array.IndexOf(keys, new Key(9)) * 10 + (Array.IndexOf(keys, new Key(7)) + 1);
        }

        public static int ObjectIndexOf()
        {
            var items = new object[] { "s", 3, new Key(2) };
            return Array.IndexOf(items, new Key(2)) * 10 + Array.IndexOf<object>(items, "s");
        }
    }
}
