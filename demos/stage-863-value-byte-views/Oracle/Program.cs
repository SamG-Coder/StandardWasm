using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using ValueByteViews;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.WriteBytes, Probe.ReadBytes, Probe.AliasedView, Probe.LocalView, Probe.OutOfRange, Probe.ByteWrites, Probe.ByteWritesWithView, Probe.GuidParse];
// The plain build of Guid(string) stops first at TryParseExactX's generic `ldobj TChar` [CoreLib 5199, IL 425], off the D path.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["GuidParse"] = (-2, [5, 5199, 425]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // A `ref byte` parameter may hold a native address, so the benchmark modules import linear memory.
    memory = run.Method.Name.StartsWith("ByteWrites"),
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
