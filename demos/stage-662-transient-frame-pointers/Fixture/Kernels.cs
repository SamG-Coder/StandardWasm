using System.Runtime.InteropServices;

namespace TransientPointers
{
    public struct Msg
    {
        public int Hwnd, Message, WParam, LParam;
    }

    // WinForms' message loop (Application.LightThreadContext.FPushMessageLoop) in miniature. The MSG local
    // lives in a native frame slot because its address goes to native code; `ref msg` also goes to managed
    // methods inside the same loop. memcpy stands in for PeekMessage (it fills the slot) and DispatchMessage
    // (it reads the slot).
    public static unsafe class Loop
    {
        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        private static extern void* Copy(void* destination, void* source, nuint count);

        // A managed callee that only tests the pointer, as FContinueMessageLoop does. Like it, it stores a local
        // before the null test (the transient-pointer check must decode a callee with locals).
        private static bool Continue(Msg* msg, int remaining)
        {
            bool continueLoop = remaining > 0;
            if (msg == null) continueLoop = false;
            return continueLoop;
        }

        // Managed `ref` callees inside the loop, as PreTranslateMessage and TranslateMessage are.
        private static bool PreTranslate(ref Msg msg)
        {
            if (msg.Message == 0x0010) return true; // filtered
            msg.WParam += 1000;
            return false;
        }

        private static void Translate(ref Msg msg)
        {
            if (msg.Message == 0x0100) msg.LParam = msg.WParam * 2;
        }

        internal static Msg* Kept;

        // A managed callee that keeps the pointer: a borrow could see a stale slot through it.
        private static bool KeepPointer(Msg* msg)
        {
            Kept = msg;
            return msg != null;
        }

        public static int Pump(int[] queue)
        {
            Msg msg = default;
            Msg dispatched;
            int total = 0, next = 0;
            fixed (int* words = queue)
            {
                while (next < queue.Length)
                {
                    Copy(&msg, words + next, (nuint)sizeof(Msg));
                    next += 4;
                    if (!Continue(&msg, queue.Length - next + 4)) break;
                    if (PreTranslate(ref msg)) continue;
                    Translate(ref msg);
                    Copy(&dispatched, &msg, (nuint)sizeof(Msg));
                    total = total * 31 + dispatched.Message + dispatched.WParam * 3 + dispatched.LParam * 7 + dispatched.Hwnd;
                }
            }
            return total + msg.WParam;
        }

        public static int PumpKeepingPointer(int[] queue)
        {
            Msg msg = default;
            int total = 0;
            fixed (int* words = queue)
            {
                for (int next = 0; next < queue.Length; next += 4)
                {
                    Copy(&msg, words + next, (nuint)sizeof(Msg));
                    if (!KeepPointer(&msg)) break;
                    if (PreTranslate(ref msg)) continue;
                    total += msg.WParam;
                }
            }
            return total;
        }
    }

    public static class Kernels
    {
        private static int[] Queue() => new[] {
            1, 0x0100, 5, 0,     // WM_KEYDOWN: translated
            2, 0x0010, 9, 0,     // WM_CLOSE: filtered by PreTranslate
            3, 0x0200, 7, 11,    // WM_MOUSEMOVE
            1, 0x0100, 2, 0 };

        public static int MessageLoop() => Loop.Pump(Queue());

        public static int EmptyQueue() => Loop.Pump(new int[0]) + 17;

        public static int RejectKeptPointer() => Loop.PumpKeepingPointer(Queue());
    }
}
