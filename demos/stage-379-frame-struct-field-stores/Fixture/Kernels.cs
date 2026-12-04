using System;
using System.Runtime.InteropServices;

namespace FrameStructFieldStores
{
    // The kernel32 CRITICAL_SECTION and CONDITION_VARIABLE shapes from #343, filled by managed
    // pointer callees instead of kernel32 so the library runs without a host.
    [StructLayout(LayoutKind.Sequential)]
    public struct Section
    {
        public IntPtr DebugInfo;
        public int LockCount, RecursionCount;
        public IntPtr OwningThread, LockSemaphore, SpinCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Word { public IntPtr Pointer; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Pair { public int A, B; }

    // Each struct local's address escapes as a pointer, so it lives in a native frame slot.
    // `s.F = value` compiles to `ldloca s; <value>; stfld F` and must write that slot.
    public static unsafe class Kernels
    {
        private static int flag = 1;

        private static void InitSection(Section* s) { s->LockCount = -1; s->SpinCount = (IntPtr)7; }
        private static void Enter(Section* s) { s->RecursionCount++; }
        private static void InitWord(Word* w) { w->Pointer = (IntPtr)((long)w->Pointer + 40); }
        private static void Wait(Word* w, Section* s) { w->Pointer = (IntPtr)((long)w->Pointer + s->RecursionCount); }
        private static void Bump(Pair* p) { p->A += 1; p->B += 2; }

        // #343 as reported: a field store into the single-IntPtr struct before &variable.
        public static long ConditionVariableShape()
        {
            Section section;
            Word variable;
            variable.Pointer = (IntPtr)1;
            InitWord(&variable);
            InitSection(&section);
            Enter(&section);
            Wait(&variable, &section);
            return (long)variable.Pointer * 100 + section.LockCount * -10 + (long)section.SpinCount; // 4217
        }

        public static long StoreBeforeAddress()
        {
            Word w;
            w.Pointer = (IntPtr)1;
            InitWord(&w);
            return (long)w.Pointer; // 41
        }

        public static long StoreFromOtherField()
        {
            Pair p;
            p.B = 5;
            p.A = p.B * 3 + 1;
            Bump(&p);
            return p.A * 100 + p.B; // 1707
        }

        public static long StoreAfterAddressTaken()
        {
            Pair p = default;
            Pair* q = &p;
            p.A = 9;
            Bump(q);
            p.B = p.A + 30;
            return p.A * 100 + p.B; // 1040
        }

        // Two address-taken struct locals without field stores (worked on main): a control.
        public static long TwoPairs()
        {
            Pair a = default, b = default;
            Bump(&a);
            Bump(&b);
            Bump(&b);
            return a.A * 1000 + a.B * 100 + b.A * 10 + b.B; // 1224
        }

        // The stored value is computed across branches, so the address is not consumed by a
        // straight-line store. Stage 892: the address is the slot's own, so the store is exact.
        public static long ConditionalStore()
        {
            Pair p;
            p.A = flag > 0 ? 1 : 2;
            p.B = 0;
            Bump(&p);
            return p.A;
        }
    }
}
