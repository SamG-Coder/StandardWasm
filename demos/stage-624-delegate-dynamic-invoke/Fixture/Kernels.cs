using System;

namespace DelegateDynamicInvoke
{
    public static class Kernels
    {
        private static int count;
        private static void Bump() => count++;

        // Microsoft.Win32.SystemEvents.InvokeMarshaledCallbacks' shape: an EventHandler fast path, else
        // Delegate.DynamicInvoke on a Delegate-typed value. DynamicInvoke is reflection-based and unsupported.
        private static void Invoke(Delegate current)
        {
            if (current is EventHandler handler) handler(null, EventArgs.Empty);
            else current.DynamicInvoke(Array.Empty<object>());
        }

        // Direct delegate invocation still compiles and matches the CLR.
        public static int DirectInvocation()
        {
            count = 0;
            Action action = Bump;
            action();
            EventHandler handler = (sender, e) => count += 10;
            handler(null, EventArgs.Empty);
            return count;
        }

        public static int RejectDynamicInvoke()
        {
            count = 0;
            Invoke((Action)Bump);
            return count;
        }

        public static int RejectEventHandlerThroughInvoke()
        {
            count = 0;
            Invoke((EventHandler)((sender, e) => count += 5));
            return count;
        }
    }
}
