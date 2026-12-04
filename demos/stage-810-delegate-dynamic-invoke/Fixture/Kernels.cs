using System;
using System.Reflection;

namespace DelegateDynamicInvoke
{
    public sealed class Pool { public int Value; }

    public sealed class CountedEventArgs : EventArgs { public int Count; }

    public delegate Pool Fill(Pool pool, string text);

    // Delegate.DynamicInvoke(object[]) (#232: SystemEvents.InvokeMarshaledCallbacks, SystemEventInvokeInfo.InvokeCallback and
    // WinForms' Control.InvokeMarshaledCallbackDo). Each value kernel's result is compared with the x86 CLR's. Trap* kernels
    // reach a case the CLR converts or rejects (ArgumentException); the Wasm build must trap there, never guess.
    public static class Kernels
    {
        private static int s_count;
        private static void Bump() => s_count++;
        private static void BumpTen() => s_count += 10;

        // SystemEvents.InvokeMarshaledCallbacks' shape: a Delegate-typed value, an EventHandler fast path, else DynamicInvoke.
        private static object Invoke(Delegate current)
        {
            if (current is EventHandler handler) { handler(null, EventArgs.Empty); return "handler"; }
            return current.DynamicInvoke(Array.Empty<object>());
        }

        public static int ActionThroughDelegate()
        {
            s_count = 0;
            object result = Invoke(new Action(Bump));
            return s_count * 10 + (result == null ? 1 : 0);
        }

        public static int NullArgumentArray()
        {
            s_count = 0;
            Delegate action = new Action(Bump);
            object result = action.DynamicInvoke(null);
            return s_count * 10 + (result == null ? 1 : 0);
        }

        // Results are ints (the export returns i32): text is compared inside the kernel, on both runtimes.
        public static int EventHandlerArguments()
        {
            string seen = "";
            EventHandler handler = (sender, e) => seen = (string)sender + (e == EventArgs.Empty ? ":empty" : ":other");
            object result = ((Delegate)handler).DynamicInvoke("source", EventArgs.Empty);
            return (seen == "source:empty" ? 10 : 20) + (result == null ? 1 : 2);
        }

        public static int EventArgsSubclass()
        {
            int seen = 0;
            EventHandler handler = (sender, e) => seen = ((CountedEventArgs)e).Count + (sender == null ? 1000 : 0);
            handler.DynamicInvoke(null, new CountedEventArgs { Count = 7 });
            return seen;
        }

        public static int ReferenceResult()
        {
            Func<string, string> shout = text => text + "!";
            return (string)shout.DynamicInvoke("hey") == "hey!" ? 1 : 2;
        }

        public static int ClassParameters()
        {
            Fill fill = (pool, text) => { pool.Value = text.Length; return pool; };
            var target = new Pool();
            object result = fill.DynamicInvoke(target, "four");
            return target.Value * 10 + (ReferenceEquals(result, target) ? 1 : 0);
        }

        public static int MulticastRunsEveryEntry()
        {
            s_count = 0;
            Action both = Bump;
            both += BumpTen;
            both.DynamicInvoke();
            return s_count;
        }

        public static int MulticastReturnsLastResult()
        {
            Func<string> first = () => "first";
            Func<string> both = first + (() => "last");
            return (string)both.DynamicInvoke() == "last" ? 1 : 2;
        }

        public static int CountMismatchIsNotWrapped()
        {
            Delegate action = new Action(Bump);
            try { action.DynamicInvoke("extra"); return 0; }
            catch (TargetParameterCountException e) { return e.Message == "Parameter count mismatch." ? 1 : 2; }
            catch (TargetInvocationException) { return 3; }
        }

        public static int NullArgumentsForParameters()
        {
            Func<string, string> shout = text => text + "!";
            try { shout.DynamicInvoke(null); return 0; }
            catch (TargetParameterCountException e) { return e.Message == "Parameter count mismatch." ? 1 : 2; }
        }

        public static int TargetExceptionIsWrapped()
        {
            Action fail = () => throw new InvalidOperationException("inner text");
            try { fail.DynamicInvoke(); return 0; }
            catch (TargetInvocationException e)
            {
                return (e.InnerException is InvalidOperationException ? 100 : 200) + (e.InnerException.Message == "inner text" ? 10 : 20) +
                    (e.Message == "Exception has been thrown by the target of an invocation." ? 1 : 2);
            }
        }

        public static int NullReferenceIsWrapped()
        {
            Pool missing = null;
            Action fail = () => missing.Value = 1;
            try { fail.DynamicInvoke(); return 0; }
            catch (TargetInvocationException e) { return e.InnerException is NullReferenceException ? 1 : 2; }
        }

        public static int NullDelegateThrows()
        {
            Delegate none = null;
            try { none.DynamicInvoke(); return 0; }
            catch (NullReferenceException) { return 1; }
        }

        // Action<int> has a value-type parameter: the CLR unboxes (and widens) the argument; the helper traps.
        public static int TrapValueParameter()
        {
            int seen = 0;
            Action<int> set = value => seen = value;
            set.DynamicInvoke(5);
            return seen;
        }

        // The CLR rejects a mismatched argument with ArgumentException ("Object of type ... cannot be converted ...").
        public static int TrapMismatchedArgument()
        {
            Func<string, string> shout = text => text + "!";
            try { return ((string)shout.DynamicInvoke(new Pool())).Length; }
            catch (ArgumentException) { return -1; }
        }
    }
}
