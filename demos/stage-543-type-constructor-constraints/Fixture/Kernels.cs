using System;

namespace TypeConstructorConstraints
{
    public abstract class Handle
    {
        public int Value;
        public abstract bool IsInvalid { get; }
    }

    public sealed class FileHandle : Handle
    {
        public FileHandle() { Value = 3; }
        public FileHandle(int value) { Value = value; }
        public override bool IsInvalid => Value == 0;
    }

    public struct Pair
    {
        public int A;
    }

    public class Widget
    {
        public int Size = 11;
    }

    // SafeHandleMarshaller<T>.ManagedToUnmanagedOut's shape: a generic class whose parameter carries the
    // reference and default-constructor constraints, holding a T.
    public sealed class Out<T> where T : Handle, new()
    {
        private T handle;
        public void Set(T value) => handle = value;
        public int Read() => handle == null ? -1 : handle.Value;
    }

    public sealed class Slot<T> where T : new()
    {
        public T Item;
    }

    public static class Kernels
    {
        public static int ClassArgument()
        {
            var output = new Out<FileHandle>();
            output.Set(new FileHandle(8));
            return output.Read();
        }

        public static int NothingHeld() => new Out<FileHandle>().Read();

        public static int ValueArgument()
        {
            var slot = new Slot<Pair>();
            slot.Item.A = 9;
            return slot.Item.A;
        }

        public static int ObjectArgument() => new Slot<object>().Item == null ? 4 : 0;

        public static int IntArgument() => new Slot<int>().Item + 5;

        public static int OverloadedConstructors()
        {
            var slot = new Slot<FileHandle> { Item = new FileHandle() };
            return slot.Item.Value + new Slot<Widget> { Item = new Widget() }.Item.Size;
        }
    }
}
