using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
namespace WeakGcHandles
{
    // Control..ctor shape: a WeakReference<T> to a live object, then its target, a replaced target, and collection.
    public sealed class Node { public int Value; public Node(int v) { Value = v; } }
    public sealed class Finalizable { public static int Finalized; ~Finalizable() { Finalized++; } }
    public static class Kernels
    {
        public static int WeakAlive()
        {
            var node = new Node(7);
            var weak = new WeakReference<Node>(node);
            int result = weak.TryGetTarget(out Node target) && ReferenceEquals(target, node) ? target.Value : -1;
            GC.KeepAlive(node);
            return result;
        }
        public static int SetTarget()
        {
            var weak = new WeakReference<Node>(new Node(1));
            var second = new Node(9);
            weak.SetTarget(second);
            int result = weak.TryGetTarget(out Node target) ? target.Value : -1;
            GC.KeepAlive(second);
            return result;
        }
        public static int Handles()
        {
            var node = new Node(5);
            GCHandle weak = GCHandle.Alloc(node, GCHandleType.Weak);
            GCHandle tracking = GCHandle.Alloc(node, GCHandleType.WeakTrackResurrection);
            GCHandle normal = GCHandle.Alloc(node, GCHandleType.Normal);
            int result = ((Node)weak.Target).Value * 100 + ((Node)tracking.Target).Value * 10 + ((Node)normal.Target).Value;
            weak.Target = new Node(3);
            result = result * 10 + ((Node)weak.Target).Value;
            bool allocated = weak.IsAllocated;
            weak.Free(); tracking.Free(); normal.Free();
            GC.KeepAlive(node);
            return result * 100 + (allocated ? 10 : 0) + (weak.IsAllocated ? 1 : 0);
        }

        // A weak GCHandle's target survives a collection while a strong reference holds it.
        public static int HeldAcrossCollect()
        {
            var node = new Node(6);
            GCHandle weak = GCHandle.Alloc(node, GCHandleType.Weak);
            GC.Collect();
            int result = weak.Target is Node held ? held.Value : -1;
            weak.Free();
            GC.KeepAlive(node);
            return result;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference<Node> MakeWeak() => new WeakReference<Node>(new Node(4));
        public static int CollectedAfterGc()
        {
            WeakReference<Node> weak = MakeWeak();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return weak.TryGetTarget(out _) ? 1 : 0;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference, WeakReference) MakeFinalizable()
        {
            var target = new Finalizable();
            return (new WeakReference(target, false), new WeakReference(target, true));
        }
        public static int Resurrection()
        {
            Finalizable.Finalized = 0;
            var (shortWeak, longWeak) = MakeFinalizable();
            GC.Collect();
            int afterCollect = (shortWeak.IsAlive ? 1 : 0) * 10 + (longWeak.IsAlive ? 1 : 0);
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return afterCollect * 1000 + Finalizable.Finalized * 100 + (shortWeak.IsAlive ? 10 : 0) + (longWeak.IsAlive ? 1 : 0);
        }
    }
}
