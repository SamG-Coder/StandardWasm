using System;
using System.Diagnostics;
using System.Threading;

namespace ThreadRuntimeFixture
{
    // Stage 493 (lane E of #329, decision 0172): single-thread runtime QCalls through their CoreLib callers. Thread.SpinWait
    // (ThreadNative_SpinWait), Thread.Yield (ThreadNative_YieldThread), Thread.Name (ThreadNative_InformThreadNameChange) and
    // Debugger.Log (DebugDebugger_Log). The same cases run on the x86 CLR's main thread and in Edge. Each case packs up to six
    // fields of -100..899 into one long (see Pack).
    public static class Cases
    {
        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        private static int Hash(string text)
        {
            if (text == null) return 799;
            uint hash = 2166136261;
            for (int i = 0; i < text.Length; i++) hash = (hash ^ text[i]) * 16777619;
            return (int)(hash % 799);
        }

        // SpinWait with 0, 1 and 1000 iterations returns; Yield returns (its result depends on which other threads are ready,
        // so only completion is compared).
        public static long SpinAndYield()
        {
            Thread.SpinWait(0);
            Thread.SpinWait(1);
            Thread.SpinWait(1000);
            Thread.Yield();
            return Pack(Pack(0, 1), 1);
        }

        // The main thread's name: unset at first, then set, then renamed (allowed since .NET 6).
        public static long ThreadName()
        {
            Thread thread = Thread.CurrentThread;
            long packed = Pack(0, Hash(thread.Name));
            thread.Name = "stage493";
            packed = Pack(packed, Hash(thread.Name));
            thread.Name = "renamed";
            packed = Pack(packed, Hash(thread.Name));
            return packed;
        }

        // Debugger.Log with no debugger attached: dropped, for any level, category and message (null included).
        public static long DebuggerLog()
        {
            Debugger.Log(0, "stage493", "message\n");
            Debugger.Log(5, null, null);
            return Pack(Pack(0, 1), Debugger.IsAttached ? 1 : 0);
        }
    }
}
