using System;

namespace RefStructFields
{
    // CsWin32's HDC shape: a readonly one-word handle struct with a computed getter.
    public readonly struct DeviceContext
    {
        public readonly IntPtr Value;
        public DeviceContext(IntPtr value) { Value = value; }
        public bool IsNull => Value == IntPtr.Zero;
    }

    public struct PaintInfo
    {
        public int left, top, right, bottom;
    }

    public struct BlockingInfo
    {
        public int depth;
        public void Pop() => depth--;
    }

    // SetBkModeScope's shape: a readonly ref struct whose Dispose calls a member of a readonly field (ldflda _hdc).
    public readonly ref struct BackgroundModeScope
    {
        private readonly DeviceContext _hdc;
        private readonly int _previousMode;

        public BackgroundModeScope(DeviceContext hdc, int previousMode)
        {
            _hdc = hdc;
            _previousMode = previousMode;
        }

        public int Dispose() => _hdc.IsNull ? -1 : _previousMode;
    }

    // BeginPaintScope's Dispose shape: a readonly field passed as an `in` argument (EndPaint(HWND, in _paintStruct)).
    public readonly ref struct PaintScope
    {
        private readonly PaintInfo _paintStruct;

        public PaintScope(PaintInfo paint) { _paintStruct = paint; }

        static int EndPaint(int window, in PaintInfo paint) => window * 1000 + paint.right * 10 + paint.bottom;

        public int Dispose() => EndPaint(7, in _paintStruct);
    }

    // ThreadBlockingInfo.Scope's Dispose shape: a mutable ref struct calls a mutating method on its own field.
    public ref struct BlockingScope
    {
        private BlockingInfo _info;
        private object _owner;

        public BlockingScope(BlockingInfo info, object owner)
        {
            _info = info;
            _owner = owner;
        }

        public int Depth => _info.depth;

        public void Dispose()
        {
            if (_owner != null)
            {
                _info.Pop();
                _owner = null;
            }
        }
    }

    // Stage 639 (#329 lane C3b): the address of an ordinary field of a ref struct's `this` (ldarg.0; ldflda F) as a call
    // receiver or an `in` argument. WinForms' paint path disposes CsWin32 scopes this way (BeginPaintScope,
    // SetBkModeScope, SetTextColorScope, SelectObjectScope).
    public static class Kernels
    {
        static BlockingInfo Blocking(int depth)
        {
            BlockingInfo info = default;
            info.depth = depth;
            return info;
        }

        static PaintInfo Paint(int right, int bottom)
        {
            PaintInfo paint = default;
            paint.left = 1;
            paint.top = 2;
            paint.right = right;
            paint.bottom = bottom;
            return paint;
        }

        public static int ReadonlyFieldReceiver()
        {
            var scope = new BackgroundModeScope(new DeviceContext((IntPtr)5), 2);
            return scope.Dispose();
        }

        public static int ReadonlyFieldReceiverNull()
        {
            var scope = new BackgroundModeScope(new DeviceContext(IntPtr.Zero), 2);
            return scope.Dispose();
        }

        public static int ReadonlyFieldInArgument()
        {
            var scope = new PaintScope(Paint(30, 4));
            return scope.Dispose();
        }

        public static int MutatingFieldCall()
        {
            var scope = new BlockingScope(Blocking(3), "owner");
            scope.Dispose();
            int once = scope.Depth;
            scope.Dispose(); // the owner is gone: no second Pop
            return once * 10 + scope.Depth;
        }
    }
}
