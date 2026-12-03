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
    Probe.ContainsAnyTwo, Probe.FrameworkNameParse, Probe.FrameworkNameProfile];
// FrameworkName..ctor gets past Contains and stops where MemoryExtensions.Split does (Stage 647): the located -2 at
// ProbabilisticMap..ctor's `ref uint map = ref _e0` (CoreLib MethodDef 15178, IL 0x3b), lane G1b's site.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["FrameworkNameParse"] = (-2, [4, 15178, 59]), ["FrameworkNameProfile"] = (-2, [4, 15178, 59]),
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
