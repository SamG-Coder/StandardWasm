using System;

namespace CalendarShapes;

// #401 sweep: two CoreLib -1 sites.
// - DateTime.DateToTicks: `ReadOnlySpan<uint> days = leap ? DaysToMonth366 : DaysToMonth365;`
//   joins two static-data spans and stores the result.
// - CalendarData.LoadCalendarDataFromSystemCore: `NormalizeCalendarId(ref calendarId, ref
//   localeName)` passes managed references to its own parameters.
public enum CalendarId : ushort { Gregorian = 1, Japan = 3, Taiwan = 4 }
public enum Offset : short { Back = -300, None = 0, Forward = 250 }

public static class Probe
{
    private static ReadOnlySpan<uint> DaysToMonth365 => [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334, 365];
    private static ReadOnlySpan<uint> DaysToMonth366 => [0, 31, 60, 91, 121, 152, 182, 213, 244, 274, 305, 335, 366];

    private static bool IsLeap(int year) => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

    private static uint DayOfYear(int year, int month, int day)
    {
        ReadOnlySpan<uint> days = IsLeap(year) ? DaysToMonth366 : DaysToMonth365;
        return days[month - 1] + (uint)day - 1;
    }

    public static int DaysBefore() => (int)(DayOfYear(2024, 3, 1) * 1000 + DayOfYear(2023, 3, 1));

    public static int SpanJoinLoop()
    {
        int total = 0;
        for (int year = 1999; year <= 2004; year++) total = total * 3 + (int)DayOfYear(year, 12, 31);
        return total;
    }

    private static void Normalize(ref CalendarId id, ref string name)
    {
        if (id == CalendarId.Taiwan) { id = CalendarId.Gregorian; name = "zh-TW-normalized"; }
    }

    private static int Load(string name, CalendarId id)
    {
        Normalize(ref id, ref name);
        return (int)id * 1000 + name.Length;
    }

    public static int NormalizeThroughRefs() => Load("zh-TW", CalendarId.Taiwan) * 10 + Load("ja-JP", CalendarId.Japan);

    private static void Append(ref string text, string suffix) => text += suffix;

    private static string Build(string text)
    {
        Append(ref text, "-a");
        Append(ref text, "-b");
        return text;
    }

    public static int RefParameterString() => Build("x").Length * 100 + Build("long").Length;

    // Signed 16-bit references: a short parameter and a short enum parameter, written through
    // `ref` in a callee and read back with sign extension.
    private static void Shift(ref short value, ref Offset offset) { value -= 1000; offset = Offset.Back; }

    private static int SignedPair(short value, Offset offset)
    {
        Shift(ref value, ref offset);
        return value * 1000 + (int)offset;
    }

    public static int SignedShortRefs() => SignedPair(200, Offset.Forward);

    private static void Bump(ref ushort value) => value += 10;

    public static int UnsignedShortLocal()
    {
        ushort counter = 65530;
        Bump(ref counter);
        Bump(ref counter);
        return counter;
    }

    // CoreLib's own DateTime.DateToTicks.
    public static int CoreLibTicks() => (int)(new DateTime(2024, 3, 1).Ticks / 864000000000L);
}
