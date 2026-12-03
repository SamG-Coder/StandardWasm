using System;
using System.Collections.Generic;

namespace ConstrainedReferenceReceivers
{
    public abstract class Widget
    {
        public abstract bool Ready { get; }
    }

    public sealed class Lamp : Widget
    {
        public bool On;
        public override bool Ready => On;
    }

    public class Named
    {
        public string Name;
        public override string ToString() => Name;
        public override int GetHashCode() => Name.Length * 7;
    }

    public sealed class Loud : Named
    {
        public override string ToString() => "<" + Name + ">";
    }

    // Compiled strictly: every kernel builds and must return the x86 CLR's value. Each one reaches
    // `constrained. T callvirt M` with a reference type T and an M without arguments, through a receiver
    // address that is not the straight-line `ldarga; constrained.` form.
    public static class Kernels
    {
        // A `ref T` parameter: `ldarg.0; constrained. !!0; callvirt`, as in WinForms' IsOwnerHandleCreated.
        private static bool IsReady<T>(ref T widget) where T : Widget => widget.Ready;
        private static string TextOf<T>(ref T value) => value.ToString();
        private static int HashOf<T>(ref T value) => value.GetHashCode();

        // The override of the referenced object's exact class runs, whatever T is.
        public static int ReadyThroughReference()
        {
            var lamp = new Lamp { On = true };
            Widget other = new Lamp();
            return (IsReady(ref lamp) ? 10 : 0) + (IsReady(ref other) ? 1 : 0);
        }

        public static int TextThroughReference()
        {
            var named = new Named { Name = "abc" };
            Named loud = new Loud { Name = "hey" };
            string text = "hello";
            return TextOf(ref named).Length * 100 + TextOf(ref loud).Length * 10 + TextOf(ref text).Length;
        }

        public static int HashThroughReference()
        {
            var named = new Named { Name = "abcd" };
            return HashOf(ref named);
        }

        // The address is dereferenced first, so a null reference throws NullReferenceException at the call.
        public static int NullThroughReference()
        {
            Named named = null;
            try { return TextOf(ref named).Length; }
            catch (NullReferenceException) { return -7; }
        }

        // CoreLib's ObjectEqualityComparer<T>.GetHashCode keeps its `ldarga.s` across a null test and a branch
        // before `constrained. !0 callvirt Object::GetHashCode` (the WinForms trap at IL_0025).
        public static int ComparerHash() => EqualityComparer<Named>.Default.GetHashCode(new Named { Name = "xy" });

        public static int ComparerHashOfNull() => EqualityComparer<Named>.Default.GetHashCode(null);
    }
}
