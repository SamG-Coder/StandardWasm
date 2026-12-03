using System;
using System.Runtime.InteropServices;

namespace NativeValueBorrows
{
    public struct Pair
    {
        public int Low;
        public long High;
    }

    // The shape of System.Diagnostics.Tracing.EventDescriptor: an explicit layout whose methods
    // take their receiver by value.
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    public struct Descriptor
    {
        [FieldOffset(0)] private int traceLoggingId;
        [FieldOffset(0)] private ushort id;
        [FieldOffset(5)] private byte opcode;
        [FieldOffset(8)] private long keywords;

        public Descriptor(ushort id, byte opcode, long keywords)
        {
            traceLoggingId = 0;
            this.id = id;
            this.opcode = opcode;
            this.keywords = keywords;
        }

        public byte Opcode => opcode;

        public long Mask(long extra) => keywords | extra;
    }

    public struct Metadata
    {
        public Descriptor Descriptor;
        public int Level;
    }

    public static unsafe class Kernels
    {
        private static readonly Guid Stored = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        private static readonly Metadata[] Table = { new Metadata { Descriptor = new Descriptor(4, 9, 0x30), Level = 2 } };

        // The shape of ActivityTracker.OnStart(..., ref Guid activityId, ref Guid relatedActivityId, ...).
        private static void Start(string name, ref Guid activity, ref Guid related, int options)
        {
            related = activity;
            activity = Stored;
        }

        private static void Fill(ref Pair pair, int low)
        {
            pair.Low += low;
            pair.High = pair.Low * 1000L;
        }

        private static int FirstByte(Guid* value) => value == null ? -1 : ((byte*)value)[0];

        // EventSource's shape: both Guids lent by ref, then one address published as a pointer.
        public static int BorrowedGuids()
        {
            Guid* relatedActivityId = null;
            Guid activity = Guid.Empty;
            Guid related = Stored;
            Start("event", ref activity, ref related, 0);
            relatedActivityId = &activity;
            Guid* other = &related;
            return FirstByte(relatedActivityId) * 100 + FirstByte(other);
        }

        // The callee reads the current value and writes it back; the pointer then sees the result.
        public static long BorrowedPair()
        {
            Pair pair = new Pair { Low = 5, High = 1 };
            pair.Low = 7;
            Fill(ref pair, 3);
            Pair* pointer = &pair;
            return pointer->High + pointer->Low;
        }

        // A borrow inside a try whose handler only rethrows.
        public static long BorrowInsideTry()
        {
            try
            {
                Pair pair = new Pair { Low = 1 };
                Fill(ref pair, 41);
                Pair* pointer = &pair;
                return pointer->High;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
        }

        // An explicit-layout field reached through a ref local, as EventMetadata.Descriptor.
        public static long ExplicitReceiver()
        {
            ref Metadata entry = ref Table[0];
            return entry.Descriptor.Opcode * 1000L + entry.Descriptor.Mask(1) + entry.Level;
        }

        // A pointer to the slot exists before the call: the callee could reach the slot through it.
        public static long RejectPointerBeforeCall()
        {
            Pair pair = new Pair { Low = 2 };
            Pair* pointer = &pair;
            Fill(ref pair, 1);
            return pointer->High;
        }

        // A loop re-enters the borrow after the pointer was published.
        public static long RejectBorrowInLoop()
        {
            Pair pair = new Pair();
            long total = 0;
            for (int i = 0; i < 3; i++)
            {
                Fill(ref pair, i);
                Pair* pointer = &pair;
                total += pointer->High;
            }
            return total;
        }
    }
}
