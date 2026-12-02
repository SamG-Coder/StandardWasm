using System;

namespace EventPipeFixture
{
    // Stage 481 (lane E of #329, decision 0140): EventPipe providers, events and activity IDs with no
    // trace session attached, the state of every launch. The same case code is compiled twice. In the
    // fixture (Wasm), Pipe's methods are the QCalls CoreLib declares, which the launch answers from
    // eventpipe-host.mjs. In the oracle (Windows x86 CLR), Pipe calls CoreLib's own internal
    // EventPipeInternal methods. Handles are compared only by identity and zero-ness. Each case packs up to
    // six fields of -100..899 into one long (see Pack).
    public static unsafe class Cases
    {
        private const uint Get = 1, Set = 2, Create = 3, GetSet = 4, CreateSet = 5;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;
        private static int Flag(bool value) => value ? 1 : 0;

        // Writes text as a NUL-terminated UTF-16 string into buffer (at least text.Length + 1 units).
        private static ushort* Name(ushort* buffer, string text)
        {
            for (int i = 0; i < text.Length; i++) buffer[i] = text[i];
            buffer[text.Length] = 0;
            return buffer;
        }

        private static void Fill(byte* guid, int seed)
        {
            for (int i = 0; i < 16; i++) guid[i] = (byte)(seed + i);
        }

        private static bool Same(byte* left, byte* right)
        {
            for (int i = 0; i < 16; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static bool Zero(byte* guid)
        {
            for (int i = 0; i < 16; i++) if (guid[i] != 0) return false;
            return true;
        }

        // Leaves the thread's EventPipe activity ID zero, as at startup.
        private static void ResetActivity(byte* scratch)
        {
            for (int i = 0; i < 16; i++) scratch[i] = 0;
            Pipe.EventActivityIdControl(Set, scratch);
        }

        // A provider by name: creation, lookup, a second creation with the same name, deletion.
        public static long ProviderLifecycle()
        {
            ushort* name = stackalloc ushort[64];
            Name(name, "StandardWasm-Stage475-Lifecycle");
            IntPtr first = Pipe.CreateProvider(name, IntPtr.Zero, null);
            long packed = Pack(0, Flag(first != IntPtr.Zero));
            packed = Pack(packed, Flag(Pipe.GetProvider(name) == first));
            IntPtr second = Pipe.CreateProvider(name, IntPtr.Zero, null);
            packed = Pack(packed, Flag(second != IntPtr.Zero));
            packed = Pack(packed, Flag(second == first));
            Pipe.DeleteProvider(first);
            IntPtr after = Pipe.GetProvider(name);
            packed = Pack(packed, after == IntPtr.Zero ? 0 : after == second ? 2 : 3);
            if (second != IntPtr.Zero && second != first) Pipe.DeleteProvider(second);
            return Pack(packed, Flag(Pipe.GetProvider(name) == IntPtr.Zero));
        }

        // Lookup of an unknown name and of a name that differs only in case.
        public static long ProviderNames()
        {
            ushort* name = stackalloc ushort[64];
            long packed = Pack(0, Flag(Pipe.GetProvider(Name(name, "StandardWasm-Stage475-Missing")) == IntPtr.Zero));
            IntPtr provider = Pipe.CreateProvider(Name(name, "StandardWasm-Stage475-Case"), IntPtr.Zero, null);
            IntPtr folded = Pipe.GetProvider(Name(name, "standardwasm-stage475-case"));
            packed = Pack(packed, folded == provider ? 1 : folded == IntPtr.Zero ? 0 : 2);
            Pipe.DeleteProvider(provider);
            return Pack(packed, Flag(Pipe.GetProvider(Name(name, "StandardWasm-Stage475-Case")) == IntPtr.Zero));
        }

        // Event definitions under one provider, and writes that no session receives.
        public static long Events()
        {
            ushort* name = stackalloc ushort[64];
            byte* metadata = stackalloc byte[8];
            byte* descriptor = stackalloc byte[16];
            byte* activity = stackalloc byte[16];
            int* payload = stackalloc int[1];
            IntPtr provider = Pipe.CreateProvider(Name(name, "StandardWasm-Stage475-Events"), IntPtr.Zero, null);
            IntPtr first = Pipe.DefineEvent(provider, 1, 0x10, 0, 4, null, 0);
            IntPtr again = Pipe.DefineEvent(provider, 1, 0x10, 0, 4, null, 0);
            for (int i = 0; i < 8; i++) metadata[i] = (byte)i;
            IntPtr other = Pipe.DefineEvent(provider, 2, 0x20, 1, 5, metadata, 8);
            long packed = Pack(0, Flag(first != IntPtr.Zero));
            packed = Pack(packed, Flag(again == first));
            packed = Pack(packed, Flag(other != IntPtr.Zero && other != first));
            packed = Pack(packed, Flag(first != provider));
            // EventData { ulong Ptr; uint Size; uint Reserved } describing one int.
            *payload = 475;
            *(ulong*)descriptor = (ulong)(long)(IntPtr)payload;
            *(uint*)(descriptor + 8) = 4;
            *(uint*)(descriptor + 12) = 0;
            Fill(activity, 0x40);
            Pipe.WriteEventData(first, descriptor, 1, null, null);
            Pipe.WriteEventData(other, descriptor, 1, activity, activity);
            Pipe.DeleteProvider(provider);
            return Pack(packed, Flag(*payload == 475));
        }

        // Get, Set and GetSet on the thread's EventPipe activity ID.
        public static long ActivityBasics()
        {
            byte* id = stackalloc byte[16];
            byte* expected = stackalloc byte[16];
            ResetActivity(id);
            Fill(id, 0x55);
            long packed = Pack(0, Pipe.EventActivityIdControl(Get, id));
            packed = Pack(packed, Flag(Zero(id)));
            Fill(id, 0x10);
            packed = Pack(packed, Pipe.EventActivityIdControl(Set, id));
            Fill(id, 0x77);
            Pipe.EventActivityIdControl(Get, id);
            Fill(expected, 0x10);
            packed = Pack(packed, Flag(Same(id, expected)));
            Fill(id, 0x20);
            packed = Pack(packed, Pipe.EventActivityIdControl(GetSet, id));
            bool returnedOld = Same(id, expected);
            Pipe.EventActivityIdControl(Get, id);
            Fill(expected, 0x20);
            packed = Pack(packed, Flag(returnedOld) + 2 * Flag(Same(id, expected)));
            ResetActivity(id);
            return packed;
        }

        // Create and CreateSet: a fresh ID's form, and which ID each leaves current.
        public static long ActivityCreate()
        {
            byte* id = stackalloc byte[16];
            byte* expected = stackalloc byte[16];
            Fill(id, 0x30);
            Pipe.EventActivityIdControl(Set, id);
            Fill(expected, 0x30);
            long packed = Pack(0, Pipe.EventActivityIdControl(Create, id));
            packed = Pack(packed, Flag(!Zero(id) && !Same(id, expected)));
            packed = Pack(packed, id[7] >> 4);
            packed = Pack(packed, id[8] >> 6);
            Pipe.EventActivityIdControl(Get, id);
            packed = Pack(packed, Flag(Same(id, expected)));
            Fill(id, 0x66);
            int status = Pipe.EventActivityIdControl(CreateSet, id);
            bool returnedOld = Same(id, expected);
            Pipe.EventActivityIdControl(Get, id);
            bool fresh = !Zero(id) && !Same(id, expected);
            ResetActivity(id);
            return Pack(packed, Flag(status == 0) + 2 * Flag(returnedOld) + 4 * Flag(fresh));
        }

        // Control codes outside 1..5, and the ID they leave.
        public static long ActivityInvalid()
        {
            byte* id = stackalloc byte[16];
            byte* expected = stackalloc byte[16];
            Fill(id, 0x12);
            Pipe.EventActivityIdControl(Set, id);
            long packed = Pack(0, Pipe.EventActivityIdControl(0, id));
            packed = Pack(packed, Pipe.EventActivityIdControl(6, id));
            packed = Pack(packed, Pipe.EventActivityIdControl(99, id));
            Pipe.EventActivityIdControl(Get, id);
            Fill(expected, 0x12);
            packed = Pack(packed, Flag(Same(id, expected)));
            ResetActivity(id);
            return packed;
        }

        // Whether EventPipe's activity ID and ETW's (advapi32 EventActivityIdControl) are one value.
        public static long ActivityIsolation()
        {
            byte* id = stackalloc byte[16];
            byte* pipe = stackalloc byte[16];
            byte* etw = stackalloc byte[16];
            ResetActivity(id);
            for (int i = 0; i < 16; i++) id[i] = 0;
            Pipe.EtwActivityIdControl(Set, id);
            Fill(pipe, 0x21);
            Fill(id, 0x21);
            Pipe.EventActivityIdControl(Set, id);
            Pipe.EtwActivityIdControl(Get, id);
            long packed = Pack(0, Flag(Same(id, pipe)) + 2 * Flag(Zero(id)));
            Fill(etw, 0x42);
            Fill(id, 0x42);
            Pipe.EtwActivityIdControl(Set, id);
            Pipe.EventActivityIdControl(Get, id);
            packed = Pack(packed, Flag(Same(id, pipe)) + 2 * Flag(Same(id, etw)));
            ResetActivity(id);
            for (int i = 0; i < 16; i++) id[i] = 0;
            Pipe.EtwActivityIdControl(Set, id);
            return packed;
        }
    }
}
