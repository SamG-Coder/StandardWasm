using System.Reflection;
using System.Runtime.InteropServices;

namespace EventPipeFixture
{
    // The oracle's Pipe: the same entries reached through CoreLib's own internal EventPipeInternal methods,
    // which the Windows x86 CLR binds to its EventPipe (QCalls are bound only for CoreLib, so an ordinary
    // DllImport("QCall") cannot reach them). Each method turns the raw arguments into what CoreLib's wrapper
    // takes and returns the raw result, so Cases.cs runs unchanged on both sides. ETW is the real advapi32.
    internal static unsafe class Pipe
    {
        private static readonly Type Internal =
            typeof(object).Assembly.GetType("System.Diagnostics.Tracing.EventPipeInternal", true)!;

        // The managed wrapper (not the generated P/Invoke stub) with this name and first parameter type.
        private static MethodInfo Method(string name, Type first) =>
            Internal.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Single(m => m.Name == name && m.GetParameters()[0].ParameterType == first);

        private static string Text(ushort* text) => new string((char*)text);
        private static object? Call(MethodInfo method, params object?[] args) => method.Invoke(null, args);
        private static object Ptr(void* pointer, Type type) => Pointer.Box(pointer, type);

        internal static IntPtr CreateProvider(ushort* name, IntPtr callback, void* context)
        {
            if (callback != IntPtr.Zero) throw new NotSupportedException("Stage 481 creates providers without callbacks.");
            MethodInfo method = Method("CreateProvider", typeof(string));
            Type[] types = method.GetParameters().Select(p => p.ParameterType).ToArray();
            // Reflection passes a function-pointer parameter as an IntPtr.
            return (IntPtr)Call(method, Text(name), IntPtr.Zero, Ptr(context, types[2]))!;
        }

        internal static IntPtr GetProvider(ushort* name) => (IntPtr)Call(Method("GetProvider", typeof(string)), Text(name))!;

        internal static IntPtr DefineEvent(IntPtr provider, uint eventId, long keywords, uint version, uint level,
            void* metadata, uint metadataLength) =>
            (IntPtr)Call(Method("DefineEvent", typeof(IntPtr)), provider, eventId, keywords, version, level,
                Ptr(metadata, typeof(void*)), metadataLength)!;

        internal static void DeleteProvider(IntPtr provider) => Call(Method("DeleteProvider", typeof(IntPtr)), provider);

        internal static int EventActivityIdControl(uint control, byte* activityId)
        {
            object?[] args = { control, new Guid(new ReadOnlySpan<byte>(activityId, 16)) };
            int status = (int)Call(Method("EventActivityIdControl", typeof(uint)), args)!;
            ((Guid)args[1]!).TryWriteBytes(new Span<byte>(activityId, 16));
            return status;
        }

        internal static void WriteEventData(IntPtr eventHandle, void* data, uint count, byte* activityId, byte* relatedActivityId)
        {
            MethodInfo method = Method("WriteEventData", typeof(IntPtr));
            Type[] types = method.GetParameters().Select(p => p.ParameterType).ToArray();
            Call(method, eventHandle, Ptr(data, types[1]), count, Ptr(activityId, types[3]), Ptr(relatedActivityId, types[4]));
        }

        [DllImport("advapi32.dll", EntryPoint = "EventActivityIdControl")]
        internal static extern int EtwActivityIdControl(uint control, byte* activityId);
    }
}
