using System;

namespace InheritedInterfaceDefaults
{
    // The shape of CsWin32's handle interface: `object? Wrapper => this` is a default interface method. HWND implements
    // Handle explicitly and inherits Wrapper; WinForms' Control implements Handle explicitly beside a public IntPtr
    // Handle and inherits Wrapper too.
    public interface IHandle<THandle> where THandle : unmanaged
    {
        THandle Handle { get; }
        object Wrapper => this;
    }

    public readonly struct Hwnd : IHandle<Hwnd>, IEquatable<Hwnd>
    {
        public readonly nint Value;
        public Hwnd(nint value) => Value = value;
        Hwnd IHandle<Hwnd>.Handle => this;
        public bool Equals(Hwnd other) => other.Value == Value;
    }

    public class Control : IHandle<Hwnd>
    {
        public nint Raw;
        public IntPtr Handle => Raw;
        Hwnd IHandle<Hwnd>.Handle => new Hwnd(Raw);
    }

    public sealed class Button : Control { }

    // A value type that overrides the default keeps its own body.
    public readonly struct Wrapped : IHandle<Hwnd>
    {
        private readonly object _owner;
        private readonly nint _value;
        public Wrapped(object owner, nint value) { _owner = owner; _value = value; }
        public Hwnd Handle => new Hwnd(_value);
        public object Wrapper => _owner;
    }

    // The shape of CsWin32's generic PInvoke wrappers (PInvoke.SetParent<T1, T2>): `constrained. T callvirt get_Handle`
    // and then `constrained. T callvirt get_Wrapper` to keep the owner alive across the call.
    public static class Native
    {
        private static nint s_lastCall;
        private static int s_wrappers;

        private static nint SetParentCore(Hwnd child, Hwnd parent)
        {
            nint previous = s_lastCall;
            s_lastCall = child.Value * 100 + parent.Value;
            return previous;
        }

        private static void KeepAlive(object wrapper)
        {
            if (wrapper is Hwnd) s_wrappers += 1;
            else if (wrapper is Control) s_wrappers += 10;
            else if (wrapper != null) s_wrappers += 100;
            GC.KeepAlive(wrapper);
        }

        public static nint SetParent<T1, T2>(T1 child, T2 parent) where T1 : IHandle<Hwnd> where T2 : IHandle<Hwnd>
        {
            nint result = SetParentCore(child.Handle, parent.Handle);
            KeepAlive(child.Wrapper);
            KeepAlive(parent.Wrapper);
            return result;
        }

        public static int Result()
        {
            int result = (int)s_lastCall * 1000 + s_wrappers;
            s_lastCall = 0;
            s_wrappers = 0;
            return result;
        }
    }

    public static class Kernels
    {
        public static int ControlAndHandle()
        {
            Native.SetParent(new Button { Raw = 5 }, new Hwnd(6));
            return Native.Result();
        }

        public static int HandleAndControl()
        {
            Native.SetParent(new Hwnd(7), new Control { Raw = 8 });
            return Native.Result();
        }

        public static int OverridingValue()
        {
            Native.SetParent(new Wrapped("owner", 1), new Hwnd(2));
            return Native.Result();
        }

        private static IHandle<Hwnd> AsHandle(Hwnd handle) => handle;

        // T = IHandle<Hwnd>, as WinForms' generic callers instantiate the wrappers: the constrained call is an interface
        // call, and the dispatcher meets a boxed Hwnd.
        public static int InterfaceTyped()
        {
            IHandle<Hwnd> child = AsHandle(new Hwnd(3));
            IHandle<Hwnd> parent = new Control { Raw = 4 };
            Native.SetParent(child, parent);
            return Native.Result();
        }

        // C#'s `((I)value).M()`: box and call the inherited default body on the box.
        public static int BoxedDefault()
        {
            object wrapper = ((IHandle<Hwnd>)new Hwnd(9)).Wrapper;
            return wrapper is Hwnd handle ? (int)handle.Value : -1;
        }

        // The default body's `this` is the box: a copy of the value, not the original.
        public static int BoxIdentity()
        {
            IHandle<Hwnd> boxed = new Hwnd(4);
            return ReferenceEquals(boxed.Wrapper, boxed) ? 1 : 0;
        }
    }
}
