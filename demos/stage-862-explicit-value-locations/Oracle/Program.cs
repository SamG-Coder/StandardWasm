using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using ExplicitValueLocations;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ByRef, Probe.FieldOut, Probe.LocalFieldOut, Probe.AliasedReceiver, Probe.GuidParse];
// Guid(string) itself still stops (Stage 862): the plain build at TryParseExactX's generic `ldobj TChar` (CoreLib MethodDef
// 5199, IL 425), and in a trapping build its D path at TryParseExactD's `MemoryMarshal.AsBytes(new Span<GuidResult>(ref
// result))`, a writable byte view of the explicit value at its location, which no span owner represents yet.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["GuidParse"] = (-2, [5, 5199, 425]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    rejection = rejections.TryGetValue(run.Method.Name, out var stop) ? new { status = stop.Status, location = stop.Location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), Path.Combine(runtime, "System.Collections.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
