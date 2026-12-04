using System;

namespace GenericHandleReferences
{
    // CsWin32-style handles and the shape of System.Private.Windows.Core's HandleRef<THandle>: a generic readonly ref
    // struct whose constructors assign `{ get; init; }` properties. C# calls the init accessors on `this` through a
    // MemberRef on the self-instantiation (`call instance void HandleRef`1<!0>::set_Handle(!0)`), and the accessors
    // store to init-only backing fields.
    public readonly struct Hwnd : IEquatable<Hwnd>
    {
        public readonly nint Value;
        public Hwnd(nint value) => Value = value;
        public bool Equals(Hwnd other) => other.Value == Value;
    }

    public interface IHandle<THandle> where THandle : unmanaged, IEquatable<THandle>
    {
        THandle Handle { get; }
    }

    public sealed class Window : IHandle<Hwnd>
    {
        private readonly nint _value;
        public Window(nint value) => _value = value;
        public Hwnd Handle => new Hwnd(_value);
    }

    public readonly ref struct HandleRef<THandle> where THandle : unmanaged, IEquatable<THandle>
    {
        public object Wrapper { get; init; }
        public THandle Handle { get; init; }

        public HandleRef(object wrapper, THandle handle)
        {
            Wrapper = wrapper;
            Handle = handle;
        }

        // `Handle = handle?.Handle ?? default`: the init accessor's argument is a two-arm diamond.
        public HandleRef(IHandle<THandle> handle)
        {
            Wrapper = handle;
            Handle = handle?.Handle ?? default;
        }

        public bool IsNull => Handle.Equals(default);
    }

    // A mutable generic struct whose constructor calls its own `set` accessors, with a compare-branch argument.
    public struct Range<T> where T : unmanaged
    {
        public T Low { get; set; }
        public T High { get; set; }
        public int Span { get; set; }

        public Range(T low, T high, int first, int last)
        {
            Low = low;
            High = high;
            Span = first <= last ? last - first : first - last;
        }
    }

    public static class Kernels
    {
        private static int Use(HandleRef<Hwnd> handle) =>
            (int)handle.Handle.Value + (handle.Wrapper == null ? 1000 : 0) + (handle.IsNull ? 10000 : 0);

        public static int FromPair() => Use(new HandleRef<Hwnd>("wrapper", new Hwnd(5)));

        public static int FromInterface() => Use(new HandleRef<Hwnd>(new Window(42)));

        public static int FromNull() => Use(new HandleRef<Hwnd>((IHandle<Hwnd>)null));

        public static int ObjectInitializer() => Use(new HandleRef<Hwnd> { Wrapper = "x", Handle = new Hwnd(9) });

        public static int SetAccessors()
        {
            var forward = new Range<long>(2, 7, 3, 10);
            var backward = new Range<int>(-1, 1, 10, 4);
            return (int)(forward.High - forward.Low) * 1000 + forward.Span * 100 + (backward.High - backward.Low) * 10 + backward.Span;
        }
    }
}
