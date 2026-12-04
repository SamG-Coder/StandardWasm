using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using CalendarEras;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.DateParts, Probe.Gregorian, Probe.Construct, Probe.Eras, Probe.Era, Probe.Year, Probe.Months, Probe.DaysInMonth, Probe.Initializer];
// Strict builds stop at located -2 sites (see the README): GregorianCalendar at Ordinal.EqualsIgnoreCase_Scalar
// (MethodDef 14333 until Stage 668, which moved the stop to CompareInfo.NlsCompareStringOrdinalIgnoreCase [13365, IL 0x01], IL 0x0e) and the TaiwanCalendar steps, past String.IndexOf(char)'s
// `ldflda _firstChar` (MethodDef 2678, IL 0x01 until Stage 679), at Unsafe.BitCast (MethodDef 33654, IL 0x35).
int[] indexOf = [4, 33654, 53];
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["Gregorian"] = (-2, [4, 13365, 1]), ["Construct"] = (-2, indexOf), ["Eras"] = (-2, indexOf), ["Era"] = (-2, indexOf),
    ["Year"] = (-2, indexOf), ["Months"] = (-2, indexOf), ["DaysInMonth"] = (-2, indexOf), ["Initializer"] = (-2, indexOf),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = rejections.TryGetValue(run.Method.Name, out var stop) ? new { status = stop.Status, location = stop.Location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
