using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using StringSpans;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.DefaultEmpty, Probe.OverArray, Probe.Slices, Probe.SeesArrayStores, Probe.NullArray, Probe.OutOfRange,
    Probe.RangeConstructor, Probe.RangeChecks, Probe.ValueRangeConstructor, Probe.JoinStrings, Probe.JoinEdges,
    Probe.SplitRanges, Probe.SplitStrings, Probe.SplitChar];
// The Split routes get past every span site, the separator ProbabilisticMap (Stage 655, decision 0216) and the span
// substring search (Stage 665). MemoryExtensions.Split then stops returning its pooled buffer, in
// SharedArrayPool<int>.Return (CoreLib MethodDef 14890, IL 0x62, the value-type newobj of
// SharedArrayPoolThreadLocalArray); String.Split stops at Ordinal.EqualsIgnoreCase_Scalar (MethodDef 14333; past it since Stage 668, the stop is CompareInfo.NlsCompareStringOrdinalIgnoreCase, MethodDef 13365, IL 0x01;,
// IL 0x0e, Stage 470's site).
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["SplitRanges"] = (-2, [4, 14890, 98]), ["SplitStrings"] = (-2, [4, 13365, 1]), ["SplitChar"] = (-2, [4, 13365, 1]),
    // String.Join(string, string[], int, int)'s argument checks reach Ordinal.EqualsIgnoreCase_Scalar (MethodDef 14333,
    // IL 0x0e, Stage 470's located -2); JoinCore itself is lowered (JoinStringSpans).
    ["JoinStrings"] = (-2, [4, 13365, 1]),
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
