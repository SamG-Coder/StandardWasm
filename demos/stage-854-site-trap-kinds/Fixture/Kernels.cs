using System;
using System.Collections.Generic;

namespace SiteTrapKinds
{
    // Stage 854 (#232): virtual call sites whose dispatch fails for one kind of receiver (decision 0196's site traps). In a
    // trapping build each kernel's site keeps the receivers that bind and traps for the rest; the trap's message names
    // the kind, so a WinForms trap list says which shape to fix.
    public enum Shade { Light, Dark }

    // A struct that overrides nothing: Equals, GetHashCode and ToString are ValueType's.
    public struct Plain
    {
        public int X;
        public Plain(int x) { X = x; }
    }

    public static class Kernels
    {
        private static object Pick(int which) => which == 0 ? "text" : (object)EventArgs.Empty;

        // A host object (EventArgs) reaches the root Object.ToString site, as in Stage 559.
        public static int HostObject(int which) => Pick(which).ToString().Length;

        // A boxed enum reaches IConvertible.ToString(IFormatProvider), which Enum answers with its name, not through its
        // underlying integer.
        public static int EnumBox(int which)
        {
            object box = which == 0 ? (object)"bright" : Shade.Dark;
            return ((IConvertible)box).ToString(null).Length;
        }

        // A boxed struct without its own Equals reaches the root Object.Equals site (ValueType's default body).
        public static int ValueRoot(int which)
        {
            object left = which == 0 ? (object)"same" : new Plain(3), right = which == 0 ? (object)"same" : new Plain(3);
            return left.Equals(right) ? 1 : 0;
        }
    }
}
