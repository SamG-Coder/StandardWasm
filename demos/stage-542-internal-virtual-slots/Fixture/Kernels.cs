using System;

namespace InternalVirtualSlots
{
    public struct Descriptor
    {
        public int Id;
        public long Keywords;
    }

    public struct EventData
    {
        public long Pointer;
        public int Size;
        public int Reserved;
    }

    public enum WriteCode { NoError = 0, EventTooBig = 2, NoFreeBuffers = 5 }

    // C# emits `internal virtual` as an assembly-access virtual with CheckAccessOnOverride (strict, 0x200), and
    // an `in` parameter of a virtual method as `modreq(InAttribute) T&`. CoreLib's EventProviderImpl uses both.
    public unsafe class Provider
    {
        internal virtual int Internal(int value) => value;
        private protected virtual int PrivateProtected(int value) => value * 2;
        internal int CallPrivateProtected(int value) => PrivateProtected(value);
        public virtual int PublicIn(in Descriptor descriptor) => descriptor.Id;
        internal virtual int InternalIn(in Descriptor descriptor) => descriptor.Id;

        // EventProviderImpl.EventWriteTransfer's signature.
        internal virtual WriteCode WriteTransfer(in Descriptor descriptor, IntPtr handle, Guid* activity,
            Guid* related, int count, EventData* data) => WriteCode.NoError;
    }

    public sealed unsafe class EtwProvider : Provider
    {
        internal override int Internal(int value) => value + 1;
        private protected override int PrivateProtected(int value) => value * 3;
        public override int PublicIn(in Descriptor descriptor) => descriptor.Id + 50;
        internal override int InternalIn(in Descriptor descriptor) => descriptor.Id + 100;

        internal override WriteCode WriteTransfer(in Descriptor descriptor, IntPtr handle, Guid* activity,
            Guid* related, int count, EventData* data)
        {
            int size = 0;
            for (int i = 0; i < count; i++) size += data[i].Size;
            if (activity != null || related != null) return WriteCode.NoFreeBuffers;
            return size > descriptor.Id ? WriteCode.EventTooBig : WriteCode.NoError;
        }
    }

    public sealed class PipeProvider : Provider
    {
        // Overrides only the internal slot; the rest stay on Provider.
        internal override int Internal(int value) => -value;
    }

    public static unsafe class Kernels
    {
        private static Provider Make(int kind) =>
            kind == 0 ? new Provider() : kind == 1 ? (Provider)new EtwProvider() : new PipeProvider();

        public static int InternalOverride() => Make(1).Internal(5) * 100 + Make(2).Internal(5) + Make(0).Internal(1000);

        public static int PrivateProtectedOverride() => Make(1).CallPrivateProtected(7) * 100 + Make(0).CallPrivateProtected(7);

        public static int PublicInParameter()
        {
            var descriptor = new Descriptor { Id = 7 };
            return Make(1).PublicIn(in descriptor) * 100 + Make(2).PublicIn(in descriptor);
        }

        public static int InternalInParameter()
        {
            var descriptor = new Descriptor { Id = 7 };
            return Make(1).InternalIn(in descriptor) * 100 + Make(0).InternalIn(in descriptor);
        }

        // EventProvider.WriteEvent forwards to m_eventProvider.EventWriteTransfer like this.
        public static int WriteTransferShape()
        {
            var descriptor = new Descriptor { Id = 6, Keywords = -1 };
            EventData* data = stackalloc EventData[2];
            data[0].Size = 4;
            data[1].Size = 3;
            Guid activity = Guid.Empty;
            int first = (int)Make(1).WriteTransfer(in descriptor, IntPtr.Zero, null, null, 2, data);
            int second = (int)Make(1).WriteTransfer(in descriptor, IntPtr.Zero, &activity, null, 1, data);
            int third = (int)Make(2).WriteTransfer(in descriptor, IntPtr.Zero, null, null, 2, data);
            return first * 100 + second * 10 + third;
        }
    }
}
