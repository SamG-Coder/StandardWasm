using System;

namespace EnumUnderlyingType
{
    // Decision 0188 (#329 swarm G4): Type.GetEnumUnderlyingType() on runtime Type descriptors. CoreLib's
    // Enum.TryFormatUnconstrained<TEnum> runs `typeof(TEnum).GetEnumUnderlyingType()`, a virtual call on a
    // descriptor receiver, which the WinForms census reported as -2 for 47 reached methods.
    public enum Small : sbyte { A = -1 }
    public enum Octet : byte { A = 1 }
    public enum Short : short { A = 2 }
    public enum Word : ushort { A = 3 }
    public enum Plain { A = 4 }
    public enum Unsigned : uint { A = 5 }
    public enum Wide : long { A = 6 }
    public enum Huge : ulong { A = 7 }

    public static class Kernels
    {
        // Each underlying type is reported by its TypeCode, so one number carries the whole answer.
        private static int Code(Type type) => (int)Type.GetTypeCode(type);

        public static long EveryWidth()
        {
            long result = 0;
            result = result * 100 + Code(typeof(Small).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Octet).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Short).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Word).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Plain).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Unsigned).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Wide).GetEnumUnderlyingType());
            result = result * 100 + Code(typeof(Huge).GetEnumUnderlyingType());
            return result;
        }

        // The answer is the canonical primitive Type: typeof(int) identity holds, including for platform enums.
        public static int TypeofIdentity()
        {
            int result = 0;
            if (ReferenceEquals(typeof(Plain).GetEnumUnderlyingType(), typeof(int))) result |= 1;
            if (ReferenceEquals(typeof(Huge).GetEnumUnderlyingType(), typeof(ulong))) result |= 2;
            if (ReferenceEquals(typeof(DayOfWeek).GetEnumUnderlyingType(), typeof(int))) result |= 4;
            if (typeof(Octet).GetEnumUnderlyingType() == typeof(byte)) result |= 8;
            if (typeof(Octet).GetEnumUnderlyingType() != typeof(sbyte)) result |= 16;
            return result;
        }

        // A non-enum throws ArgumentException(SR.Arg_MustBeEnum, "enumType"), the primitive itself included.
        private static int Failure(Type type)
        {
            try
            {
                type.GetEnumUnderlyingType();
                return 0;
            }
            catch (ArgumentException error)
            {
                return error.GetType() == typeof(ArgumentException) && error.ParamName == "enumType" ? 1 : 2;
            }
        }

        public static int NonEnumThrows() =>
            Failure(typeof(int)) * 1000 + Failure(typeof(string)) * 100 + Failure(typeof(Enum)) * 10 + Failure(typeof(Kernels));

        // The answer is itself a descriptor: asking it again is the primitive case and throws.
        public static int UnderlyingOfUnderlying() => Failure(typeof(Plain).GetEnumUnderlyingType());

        private static Type s_missing;

        // A null receiver raises NullReferenceException at the callvirt.
        public static int NullReceiver()
        {
            try { return s_missing.GetEnumUnderlyingType() == null ? 1 : 2; }
            catch (NullReferenceException) { return -1; }
        }
    }
}
