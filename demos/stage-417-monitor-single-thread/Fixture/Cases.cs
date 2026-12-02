using System;
using System.Threading;

namespace MonitorFixture
{
    // Stage 417 (lane E of #329, decision 0144): System.Threading.Monitor on one thread. The same cases run
    // on the Windows x86 CLR's main thread and in Edge, where the compiler lowers each Monitor member to its
    // changeMonitorDepth import. With one thread the only possible owner is the current one, so entry
    // always succeeds and nests; a wait that needs another thread's Pulse cannot end. Each case packs up
    // to six fields of -100..899 into one long (see Pack).
    public static class Cases
    {
        private static long Pack(long packed, int value) => packed * 1000 + value + 100;
        private static int Flag(bool value) => value ? 1 : 0;

        // lock statements, nested on one object and on two.
        public static long NestedLocks()
        {
            object first = new object(), second = new object();
            int steps = 0;
            lock (first)
            {
                steps++;
                lock (first)
                {
                    steps++;
                    lock (second) steps++;
                }
            }
            lock (first) steps++;
            return Pack(0, steps);
        }

        // Enter(object, ref bool) sets the flag; Exit releases; an extra Exit throws.
        public static long EnterTakenAndExit()
        {
            object gate = new object();
            bool taken = false;
            Monitor.Enter(gate, ref taken);
            long packed = Pack(0, Flag(taken));
            Monitor.Exit(gate);
            int thrown = 0;
            try { Monitor.Exit(gate); }
            catch (SynchronizationLockException) { thrown = 1; }
            return Pack(packed, thrown);
        }

        // TryEnter overloads: each succeeds and nests on the owning thread; the exits balance them.
        public static long TryEnterOverloads()
        {
            object gate = new object();
            long packed = Pack(0, Flag(Monitor.TryEnter(gate)));
            packed = Pack(packed, Flag(Monitor.TryEnter(gate, 0)));
            packed = Pack(packed, Flag(Monitor.TryEnter(gate, 25)));
            bool taken = false;
            Monitor.TryEnter(gate, ref taken);
            packed = Pack(packed, Flag(taken));
            taken = false;
            Monitor.TryEnter(gate, 0, ref taken);
            packed = Pack(packed, Flag(taken));
            for (int i = 0; i < 5; i++) Monitor.Exit(gate);
            int thrown = 0;
            try { Monitor.Exit(gate); }
            catch (SynchronizationLockException) { thrown = 1; }
            return Pack(packed, thrown);
        }

        // TryEnter argument checks: a null object and a timeout below -1.
        public static long TryEnterArguments()
        {
            int nulls = 0, ranges = 0;
            try { Monitor.TryEnter(null); }
            catch (ArgumentNullException) { nulls = 1; }
            try { Monitor.TryEnter(new object(), -2); }
            catch (ArgumentOutOfRangeException) { ranges = 1; }
            bool taken = true;
            int taken2 = 0;
            try { Monitor.TryEnter(new object(), ref taken); }
            catch (ArgumentException) { taken2 = 1; }
            return Pack(Pack(Pack(0, nulls), ranges), taken2);
        }

        // Pulse and PulseAll while owning the lock have no waiter to wake; without ownership they throw.
        public static long Pulses()
        {
            object gate = new object();
            lock (gate)
            {
                Monitor.Pulse(gate);
                Monitor.PulseAll(gate);
            }
            int pulse = 0, pulseAll = 0;
            try { Monitor.Pulse(gate); }
            catch (SynchronizationLockException) { pulse = 1; }
            try { Monitor.PulseAll(gate); }
            catch (SynchronizationLockException) { pulseAll = 1; }
            return Pack(Pack(Pack(0, 1), pulse), pulseAll);
        }

        // Wait with timeout 0 while owning the lock returns false and keeps ownership; without it, throws.
        public static long WaitZero()
        {
            object gate = new object();
            bool signalled;
            lock (gate)
            {
                lock (gate) signalled = Monitor.Wait(gate, 0);
                Monitor.Pulse(gate);
            }
            int unowned = 0;
            try { Monitor.Wait(gate, 0); }
            catch (SynchronizationLockException) { unowned = 1; }
            return Pack(Pack(0, Flag(signalled)), unowned);
        }
    }
}
