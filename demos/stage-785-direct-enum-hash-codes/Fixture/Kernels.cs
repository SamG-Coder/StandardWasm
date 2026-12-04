using System;

namespace DirectEnumHashCodesFixture
{
    [Flags] public enum Mode { A = 1, B = 2, C = 4 }
    public enum Code : uint { Low = 3, High = 0xFFFF_FFF0 }
    public enum Wide : long { Big = 1L << 40 | 5, Negative = -9 }

    // Stage 785 (#232, swarm G4). C# compiles `value.GetHashCode()` on an enum local to
    // `ldloca; constrained. Mode; callvirt Object::GetHashCode`, with the enum's own TypeDef as the constrained
    // token. Stage 683 handled the generic form (`constrained. !!T`); this direct form collapsed to the underlying
    // storage and lost its enum identity. `where T : Enum` constraints admit enum arguments too.
    public static class Kernels
    {
        public static int FlagsConstant() => Mode.B.GetHashCode();

        public static int FlagsLocal()
        {
            Mode mode = Mode.A | Mode.C;
            return mode.GetHashCode();
        }

        public static int UnsignedEnum() => Code.High.GetHashCode() + Code.Low.GetHashCode();

        public static int WideEnum() => Wide.Big.GetHashCode() * 3 + Wide.Negative.GetHashCode();

        private static int EnumConstrained<T>(T value) where T : Enum => value.GetHashCode();

        private static int StructEnumConstrained<T>(T value) where T : struct, Enum => value.GetHashCode();

        public static int Constrained() => EnumConstrained(Mode.C) * 10 + StructEnumConstrained(Code.Low) +
            EnumConstrained(Wide.Negative) * 100;
    }
}
