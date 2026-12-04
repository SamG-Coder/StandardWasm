using System;
using System.Runtime.CompilerServices;

namespace RuntimeTraps
{
    // Decision 0180 (Stage 555): an ordinary library with methods the compiler cannot lower.
    // In trapping mode the module still builds, the supported entries return the CLR's values,
    // and a call of the unsupported method throws InvalidProgramException with a located message.
    public static class Probe
    {
        // Supported: arithmetic, a loop, a string and an array.
        public static int Supported()
        {
            int total = 0;
            int[] values = { 3, 5, 7, 11 };
            for (int i = 0; i < values.Length; i++) total = total * 31 + values[i];
            return total + "traps".Length;
        }

        // Supported work around a call that is never made: the trap fires only when called.
        public static int SupportedBeside(int choose)
        {
            int baseline = Supported();
            return choose == 0 ? baseline : baseline + Unsupported(choose);
        }

        // Unsupported: TypedReference (__makeref/__refvalue) has no lowering in StandardWasm.
        public static int Unsupported(int value)
        {
            int local = value;
            TypedReference reference = __makeref(local);
            return __refvalue(reference, int) * 2;
        }

        // Unsafe.AreSame<T> is a JIT intrinsic whose CoreLib body is a placeholder
        // (`throw new PlatformNotSupportedException()`). UnsafeCalls lowers it over managed locations
        // (lane C3b, Stage 698, d5c1c0a9), so this returns the CLR's value.
        public static int SameLocation()
        {
            int value = 5;
            return Unsafe.AreSame(ref value, ref value) ? 1 : 0;
        }

        // The unsupported call through an ordinary caller. On the CLR it returns 2 * value; in
        // trapping mode it throws InvalidProgramException from Unsupported's stub.
        public static int CallsUnsupported(int value) => Unsupported(value) + 1;

        // The exception a call of Unsupported throws: 1 for InvalidProgramException, 2 for another
        // exception, 0 for none. (Reading Exception.Message here would reach CoreLib's message
        // formatting, which still has -1 sites; the host checks the message text instead.)
        public static int TrapKind()
        {
            try
            {
                Unsupported(4);
                return 0;
            }
            catch (InvalidProgramException)
            {
                return 1;
            }
            catch (Exception)
            {
                return 2;
            }
        }
    }
}
