using System;

namespace RefStructGenericArguments
{
    // CsWin32's shapes: IHandle<THandle>, HWND, and System.Private.Windows.Core's `readonly ref struct HandleRef<THandle>`,
    // which implements IHandle<THandle>. The generic PInvoke wrappers declare `where T : IHandle<HWND>, allows ref struct`
    // so a HandleRef<HWND> can be passed without boxing (WinForms' InvalidateRect<HandleRef<HWND>>).
    public interface IHandle<THandle> where THandle : unmanaged
    {
        THandle Handle { get; }
        object Wrapper => this;
    }

    public readonly struct Hwnd : IHandle<Hwnd>
    {
        public readonly nint Value;
        public Hwnd(nint value) => Value = value;
        Hwnd IHandle<Hwnd>.Handle => this;
    }

    public class Control : IHandle<Hwnd>
    {
        public nint Raw;
        Hwnd IHandle<Hwnd>.Handle => new Hwnd(Raw);
    }

    public readonly ref struct HandleRef<THandle> : IHandle<THandle> where THandle : unmanaged
    {
        public object Wrapper { get; }
        public THandle Handle { get; }

        public HandleRef(object wrapper, THandle handle)
        {
            Wrapper = wrapper;
            Handle = handle;
        }
    }

    public static class Native
    {
        private static nint s_invalidated, s_parented;
        private static int s_kept;

        private static void InvalidateCore(Hwnd hwnd, bool erase) => s_invalidated = hwnd.Value * 10 + (erase ? 1 : 0);

        private static void ParentCore(Hwnd child, Hwnd parent) => s_parented = child.Value * 100 + parent.Value;

        private static void KeepAlive(object wrapper)
        {
            if (wrapper is Control) s_kept += 1;
            else if (wrapper is string) s_kept += 10;
            else if (wrapper == null) s_kept += 100;
            else s_kept += 1000;
        }

        public static void InvalidateRect<T>(T hwnd, bool erase) where T : IHandle<Hwnd>, allows ref struct
        {
            InvalidateCore(hwnd.Handle, erase);
            KeepAlive(hwnd.Wrapper);
        }

        public static void SetParent<T1, T2>(T1 child, T2 parent)
            where T1 : IHandle<Hwnd>, allows ref struct where T2 : IHandle<Hwnd>, allows ref struct
        {
            ParentCore(child.Handle, parent.Handle);
            KeepAlive(child.Wrapper);
            KeepAlive(parent.Wrapper);
        }

        public static int Result()
        {
            int result = (int)(s_invalidated * 1000 + s_parented) * 10000 + s_kept;
            s_invalidated = s_parented = 0;
            s_kept = 0;
            return result;
        }
    }

    public static class Kernels
    {
        public static int InvalidateHandleRef()
        {
            var control = new Control { Raw = 3 };
            Native.InvalidateRect(new HandleRef<Hwnd>(control, new Hwnd(3)), true);
            return Native.Result();
        }

        public static int InvalidateNullWrapper()
        {
            Native.InvalidateRect(new HandleRef<Hwnd>(null, new Hwnd(4)), false);
            return Native.Result();
        }

        public static int ParentRefStructs()
        {
            Native.SetParent(new HandleRef<Hwnd>("child", new Hwnd(5)), new HandleRef<Hwnd>(null, new Hwnd(6)));
            return Native.Result();
        }

        // The same wrapper instantiated over a class and a plain struct in one program.
        public static int MixedInstantiations()
        {
            var control = new Control { Raw = 7 };
            Native.SetParent(new HandleRef<Hwnd>(control, new Hwnd(7)), control);
            int first = Native.Result();
            Native.InvalidateRect(new Hwnd(8), true);
            return first + Native.Result();
        }
    }
}
