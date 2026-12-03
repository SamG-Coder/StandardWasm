using System;
using System.Runtime.InteropServices;
using FamilyFieldBases;

namespace FamilyFieldAccess
{
    public sealed class Tally : Counter
    {
        public override void Add(int value)
        {
            count += value;     // protected, another assembly
            total += value * 2; // protected internal, no InternalsVisibleTo
        }

        public int Total() => total;
        public int NameLength() => name.Length;

        public sealed class Inner
        {
            // A nested class of a derived type: the CLR grants family access, but the compiler does not
            // model it, so this stays a located -2.
            public static int Peek(Tally tally) => tally.count;
        }
    }

    public sealed class IntHolder : Holder<int>
    {
        public void Set(int next) => value = next;
    }

    public sealed class TokenHandle : SafeHandle
    {
        public TokenHandle() : base(IntPtr.Zero, true) { }
        public override bool IsInvalid => handle == IntPtr.Zero;
        // SafeHandle.handle is a protected IntPtr field in CoreLib.
        public int Raw() => (int)handle;
        protected override bool ReleaseHandle() => true;
    }

    public static class Kernels
    {
        public static int ProtectedField()
        {
            var tally = new Tally();
            tally.Add(5);
            tally.Add(7);
            return tally.Count;
        }

        public static int ProtectedInternalField()
        {
            var tally = new Tally();
            tally.Add(4);
            return tally.Total();
        }

        public static int ProtectedReference() => new Tally().NameLength();

        public static int GenericBaseField()
        {
            var holder = new IntHolder();
            holder.Set(41);
            return holder.Value + 1;
        }

        // SafeHandle's own constructor is a separate stop (a class-field ldflda), so the handle is
        // never constructed here; the subclass body that reads SafeHandle.handle still compiles.
        private static TokenHandle none;
        public static int CoreLibProtectedField() => none == null ? 3 : none.Raw();

        public static int RejectNestedFamilyAccess() => Tally.Inner.Peek(new Tally());
    }
}
