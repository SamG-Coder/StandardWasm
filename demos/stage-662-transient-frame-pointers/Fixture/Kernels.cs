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

        // CsWin32's `TranslateMessage(in MSG)`: pins its argument and calls one P/Invoke, so no managed code runs
        // while the caller's `in msg` borrow lasts.
        private static void ReadNative(in Msg msg, Msg* destination, nuint size)
        {
            fixed (Msg* source = &msg) Copy(destination, source, size);
        }

        // ComponentManager.FPushMessageLoop's shape: &msg also reaches a callee that keeps it (as the COM
        // FPreTranslateMessage call does), so not every pointer is transient, but the `in msg` borrow only reaches
        // a native forwarder.
        public static int PumpNativeTranslate(int[] queue)
        {
            Msg msg = default;
            Msg dispatched;
            int total = 0;
            fixed (int* words = queue)
            {
                for (int next = 0; next < queue.Length; next += 4)
                {
                    Copy(&msg, words + next, (nuint)sizeof(Msg));
                    if (!KeepPointer(&msg)) break;
                    ReadNative(in msg, &dispatched, (nuint)sizeof(Msg));
                    total = total * 31 + dispatched.Message + dispatched.WParam * 3 + dispatched.Hwnd;
                }
            }
            return total;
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

    // CsWin32's ComScope<T>: a ref struct over one pointer word, with `T**` for out-parameters.
    public unsafe ref struct Scope<T> where T : unmanaged
    {
        private readonly nint _value;
        public Scope(T* value) => _value = (nint)value;
        public T* Value => (T*)_value;
        public static implicit operator T**(in Scope<T> scope) =>
            (T**)System.Runtime.CompilerServices.Unsafe.AsPointer(ref System.Runtime.CompilerServices.Unsafe.AsRef(in scope._value));
        // As ComScope<T>.Dispose: clear the slot through `(T**)this`, then release what it held.
        public void Dispose()
        {
            nint value = _value;
            *(T**)this = null;
            if (value != 0) Released++;
        }

        public static int Released;
    }

    public unsafe class Manager
    {
        // A managed out-parameter through a native pointer, as IMsoComponentManager.FGetActiveComponent fills ppic.
        public virtual bool GetActive(int which, Msg* current, Msg** active)
        {
            if (which != 0) return false;
            *active = current;
            return true;
        }
    }

    // ComponentThreadContext.GetMessageLoopInternal's shape: `using ComScope<IMsoComponent> component = new(null);
    // if (manager.FGetActiveComponent(..., component, ...)) return Wraps(component.Value);`
    public static unsafe class Components
    {
        public static int ActiveMessage(Manager manager, int which, Msg* current)
        {
            using (Scope<Msg> component = new Scope<Msg>(null))
            {
                if (manager.GetActive(which, current, component)) return component.Value->Message + component.Value->Hwnd;
            }
            return -1;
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

        public static int NativeForwarderBorrow() => Loop.PumpNativeTranslate(Queue());

        public static unsafe int ScopeOutParameter()
        {
            Msg* current = stackalloc Msg[1];
            *current = new Msg { Hwnd = 7, Message = 0x0113, WParam = 3 };
            int first = Components.ActiveMessage(new Manager(), 0, current);
            int second = Components.ActiveMessage(new Manager(), 1, current);
            return (first * 10 + second) * 10 + Scope<Msg>.Released;
        }
    }
}
