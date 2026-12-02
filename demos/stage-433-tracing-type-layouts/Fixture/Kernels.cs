using System;
using System.Runtime.InteropServices;

namespace TracingTypeLayouts
{
    // The shape of System.Diagnostics.Tracing.EventDescriptor: an explicit layout whose declared
    // Size restates the 16 bytes its fields already cover.
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    public struct Descriptor
    {
        [FieldOffset(0)] public int TraceLoggingId;
        [FieldOffset(0)] public ushort Id;
        [FieldOffset(2)] public byte Version;
        [FieldOffset(3)] public byte Channel;
        [FieldOffset(4)] public byte Level;
        [FieldOffset(5)] public byte Opcode;
        [FieldOffset(6)] public ushort Task;
        [FieldOffset(8)] public long Keywords;

        public Descriptor(ushort id, byte version, byte level, ushort task, long keywords)
        {
            TraceLoggingId = 0;
            Id = id;
            Version = version;
            Channel = 0;
            Level = level;
            Opcode = 0;
            Task = task;
            Keywords = keywords;
        }
    }

    // Disjoint fields with a declared Size keep sequential managed slots (decision 0105); the size
    // belongs to the native layout reader.
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    public struct Padded
    {
        [FieldOffset(0)] public int Low;
        [FieldOffset(8)] public long High;
    }

    // The shape of PropertyValue.Scalar: every member at offset 0. The bool, native integer and
    // nested struct members have no slot projection, so only accesses to them are diagnosed.
    [StructLayout(LayoutKind.Explicit)]
    public struct Scalar
    {
        [FieldOffset(0)] public bool AsBoolean;
        [FieldOffset(0)] public byte AsByte;
        [FieldOffset(0)] public short AsInt16;
        [FieldOffset(0)] public int AsInt32;
        [FieldOffset(0)] public long AsInt64;
        [FieldOffset(0)] public double AsDouble;
        [FieldOffset(0)] public IntPtr AsIntPtr;
        [FieldOffset(0)] public Guid AsGuid;
        [FieldOffset(0)] public TimeSpan AsTimeSpan;
        [FieldOffset(0)] public decimal AsDecimal;
    }

    public struct PropertyValue
    {
        public readonly object Reference;
        public readonly Scalar Value;
        public readonly int Length;

        public PropertyValue(int value)
        {
            Reference = null;
            Value = new Scalar { AsInt32 = value };
            Length = 4;
        }

        public PropertyValue(long value)
        {
            Reference = null;
            Value = new Scalar { AsInt64 = value };
            Length = 8;
        }
    }

    // A delegate field whose return type is the union-carrying struct, as in TraceLoggingTypeInfo.
    public sealed class TypeInfo
    {
        public readonly Func<object, PropertyValue> Factory;
        public TypeInfo(Func<object, PropertyValue> factory) { Factory = factory; }
    }

    // The shape of ConcurrentSetItem/NameInfo: a class names itself in its base's arguments, and
    // the base constrains that argument to derive from the base (CRTP).
    public abstract class SetItem<TKey, TItem> where TItem : SetItem<TKey, TItem>
    {
        public abstract bool IsMatch(TKey key);
    }

    public sealed class NameItem : SetItem<string, NameItem>
    {
        public readonly string Name;
        public readonly int Identity;

        public NameItem(string name, int identity)
        {
            Name = name;
            Identity = identity;
        }

        public override bool IsMatch(string key) => key == Name;
    }

    public struct ItemSet<TKey, TItem> where TItem : SetItem<TKey, TItem>
    {
        private TItem[] items;

        public TItem TryGet(TKey key)
        {
            TItem[] current = items;
            if (current != null)
                for (int i = 0; i < current.Length; i++)
                    if (current[i].IsMatch(key)) return current[i];
            return null;
        }

        public void Add(TItem item)
        {
            TItem[] current = items;
            int count = current == null ? 0 : current.Length;
            var next = new TItem[count + 1];
            for (int i = 0; i < count; i++) next[i] = current[i];
            next[count] = item;
            items = next;
        }
    }

    public sealed class NameRegistry
    {
        public ItemSet<string, NameItem> Names;
    }

    // A class constraint satisfied through ordinary inheritance.
    public class Animal
    {
        public virtual int Legs => 2;
    }

    public sealed class Dog : Animal
    {
        public override int Legs => 4;
    }

    public sealed class Kennel<T> where T : Animal
    {
        private readonly T resident;
        public Kennel(T resident) { this.resident = resident; }
        public int Legs => resident.Legs;
    }

    // A generic class that names its own instantiation in its base.
    public sealed class GenericItem<T> : SetItem<T, GenericItem<T>>
    {
        public override bool IsMatch(T key) => false;
    }

    public static class Kernels
    {
        public static int DescriptorFields()
        {
            var descriptor = new Descriptor(0x1234, 2, 4, 7, 0x100000003L);
            // Id and Version share the first four bytes with TraceLoggingId.
            return descriptor.TraceLoggingId + descriptor.Level * 1000 + descriptor.Task;
        }

        public static long DescriptorKeywords()
        {
            var descriptor = new Descriptor(1, 0, 5, 9, -6);
            return descriptor.Keywords * 100 + descriptor.Opcode + descriptor.Channel;
        }

        public static int DescriptorCopy()
        {
            var original = new Descriptor(10, 1, 2, 3, 4);
            Descriptor copy = original;
            copy.TraceLoggingId = 0x7fff0005;
            return original.Id * 100000 + copy.Id + copy.Version;
        }

        public static int ScalarNarrowViews()
        {
            var scalar = new Scalar();
            scalar.AsInt64 = 0x10000fffeL;
            return scalar.AsInt32 + scalar.AsByte * 10 + scalar.AsInt16;
        }

        public static long ScalarDoubleBits()
        {
            var scalar = new Scalar();
            scalar.AsDouble = 1.5;
            return scalar.AsInt64;
        }

        public static long ScalarDefault()
        {
            Scalar scalar = default(Scalar);
            return scalar.AsInt64 + scalar.AsInt32;
        }

        public static long PropertyFactory()
        {
            var info = new TypeInfo(value => new PropertyValue((int)value));
            PropertyValue first = info.Factory(41);
            PropertyValue second = new PropertyValue(-3L);
            return first.Value.AsInt32 * 100L + first.Length + second.Value.AsInt64 * 10000;
        }

        public static int CrtpLookup()
        {
            var registry = new NameRegistry();
            registry.Names.Add(new NameItem("alpha", 11));
            registry.Names.Add(new NameItem("beta", 22));
            registry.Names.Add(new NameItem("gamma", 33));
            NameItem missing = registry.Names.TryGet("delta");
            return registry.Names.TryGet("beta").Identity + (missing == null ? 100 : 0);
        }

        public static int CrtpBaseFirst()
        {
            // The base instantiation is named before NameItem itself.
            SetItem<string, NameItem> item = new NameItem("x", 5);
            return item.IsMatch("x") ? ((NameItem)item).Identity : -1;
        }

        public static int ClassConstraint()
        {
            return new Kennel<Dog>(new Dog()).Legs * 10 + new Kennel<Animal>(new Animal()).Legs;
        }

        public static unsafe int RejectScalarBytes()
        {
            // The TraceLoggingDataCollector shape: a byte view of a union local.
            var scalar = new Scalar();
            scalar.AsInt64 = 0x0102030405060708L;
            byte* bytes = (byte*)&scalar;
            return bytes[0] * 100 + bytes[7];
        }

        public static int RejectScalarGuid()
        {
            var scalar = new Scalar();
            scalar.AsGuid = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
            return scalar.AsInt32;
        }

        public static int RejectScalarBoolean()
        {
            var scalar = new Scalar();
            scalar.AsInt32 = 2;
            return scalar.AsBoolean ? 1 : 0;
        }

        public static int RejectScalarDecimal()
        {
            var scalar = new Scalar();
            scalar.AsInt64 = 7;
            return (int)scalar.AsDecimal;
        }

        public static long RejectScalarIntPtr()
        {
            var scalar = new Scalar();
            scalar.AsInt64 = -1;
            return (long)scalar.AsIntPtr;
        }

        public static long PaddedSize()
        {
            var padded = new Padded { Low = 1, High = 2 };
            return padded.Low + padded.High;
        }

        public static int GenericSelfBase()
        {
            var set = new ItemSet<int, GenericItem<int>>();
            set.Add(new GenericItem<int>());
            return set.TryGet(3) == null ? 9 : 1;
        }
    }
}
