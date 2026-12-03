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
    Probe.RangeConstructor, Probe.RangeChecks, Probe.ValueRangeConstructor, Probe.JoinStrings,
    Probe.SplitRanges, Probe.SplitStrings, Probe.SplitChar];
// Both Split routes get past every span site and stop at ProbabilisticMap..ctor (CoreLib MethodDef 15178), at
// `ref uint map = ref _e0`: an ldflda of a field of `this` (IL 0x3b) stored to a byref local, a located -2 (#605).
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["SplitRanges"] = (-2, [4, 15178, 59]), ["SplitStrings"] = (-2, [4, 15178, 59]), ["SplitChar"] = (-2, [4, 15178, 59]),
    // String.JoinCore (MethodDef 2608) gets past its spans and stops at `ref Unsafe.Add(ref result._firstChar, n)`,
    // a write into the string it is building (IL 0xe5).
    ["JoinStrings"] = (-2, [4, 2608, 229]),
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
