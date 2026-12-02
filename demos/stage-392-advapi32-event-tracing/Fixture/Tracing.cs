using System;
using System.Runtime.InteropServices;

namespace EventTracingFixture
{
    // Stage 392 (issues #274 and #329, lane E, decision 0118): the ADVAPI32 event tracing (ETW)
    // provider API that CoreLib's EventSource reaches, with the blittable signatures CoreLib uses.
    // On the x86 CLR it calls the real advapi32 with a fresh provider GUID that no trace session
    // enables. In Wasm, advapi-host.mjs answers as a machine with no sessions. Each case packs up
    // to six fields of -100..899 into one long (see Pack).
    [StructLayout(LayoutKind.Sequential)]
    public struct ProviderGuid
    {
        public uint A;
        public ushort B, C;
        public byte D0, D1, D2, D3, D4, D5, D6, D7;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventDescriptor
    {
        public ushort Id;
        public byte Version, Channel, Level, Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventData
    {
        public ulong Pointer;
        public uint Size, Reserved;
    }

    static unsafe class Native
    {
        [DllImport("advapi32")]
        public static extern uint EventRegister(ProviderGuid* provider, IntPtr callback, void* context, long* handle);
        [DllImport("advapi32")] public static extern uint EventUnregister(long handle);
        [DllImport("advapi32")]
        public static extern int EventWriteTransfer(long handle, EventDescriptor* descriptor, ProviderGuid* activity,
            ProviderGuid* related, int count, EventData* data);
        [DllImport("advapi32")] public static extern int EventSetInformation(long handle, int informationClass, void* information, uint length);
        [DllImport("advapi32")] public static extern int EventActivityIdControl(int control, ProviderGuid* activity);
    }

    public static unsafe class Tracing
    {
        private const int GetId = 1, SetId = 2, CreateId = 3, GetSetId = 4, CreateSetId = 5;
        private const int EventProviderSetTraits = 2;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // A provider GUID no session enables: {5c0e1b0a-3f39-4d0e-9c11-7a33c1f0e392}.
        private static void Provider(ProviderGuid* guid)
        {
            guid->A = 0x5c0e1b0a; guid->B = 0x3f39; guid->C = 0x4d0e;
            guid->D0 = 0x9c; guid->D1 = 0x11; guid->D2 = 0x7a; guid->D3 = 0x33;
            guid->D4 = 0xc1; guid->D5 = 0xf0; guid->D6 = 0xe3; guid->D7 = 0x92;
        }

        private static bool IsZero(ProviderGuid* guid)
        {
            byte* bytes = (byte*)guid;
            for (int i = 0; i < 16; i++) if (bytes[i] != 0) return false;
            return true;
        }

        private static bool Same(ProviderGuid* left, ProviderGuid* right)
        {
            byte* a = (byte*)left, b = (byte*)right;
            for (int i = 0; i < 16; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // Register, write an event with one data item, unregister: all ERROR_SUCCESS, a nonzero handle.
        public static long RegisterWriteUnregister()
        {
            ProviderGuid* provider = stackalloc ProviderGuid[1];
            long* handle = stackalloc long[1];
            EventDescriptor* descriptor = stackalloc EventDescriptor[1];
            EventData* data = stackalloc EventData[1];
            int* payload = stackalloc int[1];
            Provider(provider);
            *handle = 0;
            uint registered = Native.EventRegister(provider, IntPtr.Zero, null, handle);
            descriptor->Id = 1; descriptor->Version = 0; descriptor->Channel = 0; descriptor->Level = 4;
            descriptor->Opcode = 0; descriptor->Task = 0; descriptor->Keyword = 0;
            *payload = 392;
            data->Pointer = (ulong)payload; data->Size = 4; data->Reserved = 0;
            int written = Native.EventWriteTransfer(*handle, descriptor, null, null, 1, data);
            uint unregistered = Native.EventUnregister(*handle);
            return Pack(Pack(Pack(Pack(0, (int)registered), *handle != 0 ? 1 : 0), written), (int)unregistered);
        }

        // After EventUnregister the handle is gone: writing and unregistering again report it.
        public static long WriteToClosedHandle()
        {
            ProviderGuid* provider = stackalloc ProviderGuid[1];
            long* handle = stackalloc long[1];
            EventDescriptor* descriptor = stackalloc EventDescriptor[1];
            Provider(provider);
            Native.EventRegister(provider, IntPtr.Zero, null, handle);
            descriptor->Id = 2; descriptor->Version = 0; descriptor->Channel = 0; descriptor->Level = 4;
            descriptor->Opcode = 0; descriptor->Task = 0; descriptor->Keyword = 0;
            Native.EventUnregister(*handle);
            int written = Native.EventWriteTransfer(*handle, descriptor, null, null, 0, null);
            uint again = Native.EventUnregister(*handle);
            int zero = Native.EventWriteTransfer(0, descriptor, null, null, 0, null);
            byte* traits = stackalloc byte[4];
            traits[0] = 3; traits[1] = 0; traits[2] = 0;
            int traitsClosed = Native.EventSetInformation(*handle, EventProviderSetTraits, traits, 3);
            return Pack(Pack(Pack(Pack(0, written), (int)again), zero), traitsClosed);
        }

        // EventSource registers its provider traits: a 2-byte total size, then the NUL-terminated name.
        public static long SetTraits()
        {
            ProviderGuid* provider = stackalloc ProviderGuid[1];
            long* handle = stackalloc long[1];
            byte* traits = stackalloc byte[8];
            Provider(provider);
            Native.EventRegister(provider, IntPtr.Zero, null, handle);
            traits[0] = 7; traits[1] = 0;
            traits[2] = (byte)'S'; traits[3] = (byte)'3'; traits[4] = (byte)'9'; traits[5] = (byte)'2'; traits[6] = 0;
            int set = Native.EventSetInformation(*handle, EventProviderSetTraits, traits, 7);
            int unknown = Native.EventSetInformation(*handle, 99, traits, 7);
            Native.EventUnregister(*handle);
            return Pack(Pack(0, set), unknown);
        }

        // The thread's activity ID starts as zero, SET_ID replaces it, GET_SET_ID swaps it.
        public static long ActivityIds()
        {
            ProviderGuid* id = stackalloc ProviderGuid[1];
            ProviderGuid* saved = stackalloc ProviderGuid[1];
            ProviderGuid* chosen = stackalloc ProviderGuid[1];
            int get = Native.EventActivityIdControl(GetId, saved);
            bool startsZero = IsZero(saved);
            Provider(chosen);
            *id = *chosen;
            int set = Native.EventActivityIdControl(SetId, id);
            ProviderGuid* read = stackalloc ProviderGuid[1];
            Native.EventActivityIdControl(GetId, read);
            bool setWorked = Same(read, chosen);
            // GET_SET_ID: the buffer receives the previous ID, and its old contents become current.
            *id = *saved;
            int swap = Native.EventActivityIdControl(GetSetId, id);
            bool swapReturnedChosen = Same(id, chosen);
            Native.EventActivityIdControl(GetId, read);
            bool restored = IsZero(read);
            return Pack(Pack(Pack(Pack(0, get), set), swap),
                (startsZero ? 1 : 0) | (setWorked ? 2 : 0) | (swapReturnedChosen ? 4 : 0) | (restored ? 8 : 0));
        }

        // CREATE_ID makes a fresh nonzero ID without changing the thread's; CREATE_SET_ID makes
        // one, makes it current, and returns the previous ID.
        public static long CreatedActivityIds()
        {
            ProviderGuid* first = stackalloc ProviderGuid[1];
            ProviderGuid* second = stackalloc ProviderGuid[1];
            ProviderGuid* read = stackalloc ProviderGuid[1];
            int created = Native.EventActivityIdControl(CreateId, first);
            Native.EventActivityIdControl(CreateId, second);
            Native.EventActivityIdControl(GetId, read);
            bool unchanged = IsZero(read);
            ProviderGuid* previous = stackalloc ProviderGuid[1];
            int createSet = Native.EventActivityIdControl(CreateSetId, previous);
            bool returnedPrevious = IsZero(previous);
            Native.EventActivityIdControl(GetId, read);
            bool current = !IsZero(read) && !Same(read, first) && !Same(read, second);
            // Restore the zero ID for the cases after this one.
            *read = *previous;
            Native.EventActivityIdControl(SetId, read);
            return Pack(Pack(Pack(0, created), createSet), (!IsZero(first) ? 1 : 0) | (!Same(first, second) ? 2 : 0) |
                (unchanged ? 4 : 0) | (returnedPrevious ? 8 : 0) | (current ? 16 : 0));
        }

        // An undefined control code is ERROR_INVALID_PARAMETER.
        public static long InvalidActivityControl()
        {
            ProviderGuid* id = stackalloc ProviderGuid[1];
            return Pack(Pack(0, Native.EventActivityIdControl(0, id)), Native.EventActivityIdControl(6, id));
        }

        // A null provider GUID or a null output handle is ERROR_INVALID_PARAMETER.
        public static long RegisterErrors()
        {
            ProviderGuid* provider = stackalloc ProviderGuid[1];
            long* handle = stackalloc long[1];
            Provider(provider);
            uint noGuid = Native.EventRegister(null, IntPtr.Zero, null, handle);
            uint noHandle = Native.EventRegister(provider, IntPtr.Zero, null, null);
            return Pack(Pack(0, (int)noGuid), (int)noHandle);
        }
    }
}
