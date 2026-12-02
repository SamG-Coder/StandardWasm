using System;
using System.Runtime.InteropServices;

namespace EventPipeFixture
{
    // The fixture's Pipe: CoreLib's EventPipeInternal QCall declarations with their raw signatures, which
    // the browser launch answers through eventpipe-host.mjs (decision 0140). The provider callback crosses
    // as a word; GUIDs and event data cross as addresses. ETW is advapi32's real import on both sides.
    internal static unsafe class Pipe
    {
        private const string Library = "QCall";

        [DllImport(Library, EntryPoint = "EventPipeInternal_CreateProvider")]
        internal static extern IntPtr CreateProvider(ushort* name, IntPtr callback, void* context);
        [DllImport(Library, EntryPoint = "EventPipeInternal_GetProvider")]
        internal static extern IntPtr GetProvider(ushort* name);
        [DllImport(Library, EntryPoint = "EventPipeInternal_DefineEvent")]
        internal static extern IntPtr DefineEvent(IntPtr provider, uint eventId, long keywords, uint version, uint level,
            void* metadata, uint metadataLength);
        [DllImport(Library, EntryPoint = "EventPipeInternal_DeleteProvider")]
        internal static extern void DeleteProvider(IntPtr provider);
        [DllImport(Library, EntryPoint = "EventPipeInternal_EventActivityIdControl")]
        internal static extern int EventActivityIdControl(uint control, byte* activityId);
        [DllImport(Library, EntryPoint = "EventPipeInternal_WriteEventData")]
        internal static extern void WriteEventData(IntPtr eventHandle, void* data, uint count, byte* activityId, byte* relatedActivityId);
        [DllImport("advapi32.dll", EntryPoint = "EventActivityIdControl")]
        internal static extern int EtwActivityIdControl(uint control, byte* activityId);
    }
}
