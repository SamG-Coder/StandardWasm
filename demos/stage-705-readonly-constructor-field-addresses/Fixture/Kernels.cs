using System;

namespace ReadonlyConstructorFieldAddresses
{
    // CsWin32-style handles: readonly structs over one native word.
    public readonly struct Hdc
    {
        public readonly nint Value;
        public Hdc(nint value) => Value = value;
    }

    public readonly struct Palette
    {
        public readonly nint Value;
        public Palette(nint value) => Value = value;
    }

    public struct Label
    {
        public int Code;
        public string Text;
    }

    // The shape of WinForms' DrawingEventArgs: `private readonly HDC _hdc` is cleared in the constructor with
    // `ldarg.0; ldflda _hdc; initobj HDC`. ECMA-335 II.16.1.2 lets the class's own instance constructors write and
    // address its init-only fields.
    public class DrawingArgs
    {
        private readonly object _graphics;
        private readonly Hdc _hdc;
        private Palette _oldPalette;
        private readonly Label _label;
        private readonly int _flags;

        public DrawingArgs(object graphics, int flags)
        {
            _graphics = graphics ?? throw new ArgumentNullException(nameof(graphics));
            _hdc = default;
            _oldPalette = default;
            _label = default;
            _flags = flags;
        }

        public DrawingArgs(Hdc hdc, int flags)
        {
            _hdc = hdc;
            _graphics = null;
            _oldPalette = default;
            Stamp(ref _label, flags);
            _flags = flags;
        }

        public DrawingArgs(nint raw)
        {
            if (!TryWrap(raw, out _hdc)) _flags = -1;
            _label = new Label { Code = 1 };
        }

        private static void Stamp(ref Label label, int code)
        {
            label.Code = code;
            label.Text = "stamped";
        }

        private static bool TryWrap(nint raw, out Hdc hdc)
        {
            hdc = new Hdc(raw * 2);
            return raw != 0;
        }

        public int Summary() =>
            (int)_hdc.Value * 1000 + (int)_oldPalette.Value * 100 + _label.Code * 10 + _flags +
            (_graphics == null ? 50000 : 0) + (_label.Text == null ? 0 : _label.Text.Length * 100000);
    }

    public static class Kernels
    {
        public static int ClearedInConstructor() => new DrawingArgs("graphics", 3).Summary();

        public static int RefInConstructor() => new DrawingArgs(new Hdc(4), 2).Summary();

        public static int OutInConstructor() => new DrawingArgs(3).Summary() * 10 + new DrawingArgs(0).Summary();

        public static int GuardBeforeClear()
        {
            try { return new DrawingArgs(null, 1).Summary(); }
            catch (ArgumentNullException) { return -7; }
        }
    }
}
