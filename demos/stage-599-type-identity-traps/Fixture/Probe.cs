using System.Globalization;

namespace TypeIdentityTraps
{
    // Stage 599 (decision 0180): an ordinary .NET Standard library whose calendar code pulls in
    // CoreLib's reflection paths. The GetType() table then holds a compiler-made object-array
    // layout that StandardWasm cannot give a runtime type identity (status -2). In trapping mode
    // that layout becomes a located trap in the table instead of ending the build.
    public static class Probe
    {
        // TaiwanCalendar's constructor runs GregorianCalendarHelper's, which reaches the
        // GetType() table through CoreLib's era and reflection code.
        public static int MaxYear() => new TaiwanCalendar().MaxSupportedDateTime.Year;

        // The same calendar's range through an ordinary call chain.
        public static int MinYear() => new TaiwanCalendar().MinSupportedDateTime.Year;
    }
}
