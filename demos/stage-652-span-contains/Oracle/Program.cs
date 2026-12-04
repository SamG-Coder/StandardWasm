using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanContains;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ContainsString, Probe.ContainsEmpty, Probe.ContainsSlice, Probe.ContainsArray, Probe.ContainsWide,
    Probe.ContainsAnyTwo, Probe.FrameworkNameParse, Probe.FrameworkNameProfile, Probe.IndexOfAnyThree, Probe.IndexOfAnySpan];
// FrameworkName..ctor gets past Contains and, with the separator ProbabilisticMap removed (Stage 655), stops at the
// located -2 in Ordinal.EqualsIgnoreCase_Scalar (CoreLib MethodDef 14333 until Stage 668, which moved the stop to CompareInfo.NlsCompareStringOrdinalIgnoreCase [13365, IL 0x01], IL 0x0E), lane A's Unsafe.AddByteOffset site.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["FrameworkNameParse"] = (-2, [4, 13365, 1]), ["FrameworkNameProfile"] = (-2, [4, 13365, 1]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = run.Method.Name == "IndexOfAnySpan",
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
