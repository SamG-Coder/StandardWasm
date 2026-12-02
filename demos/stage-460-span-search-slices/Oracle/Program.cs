using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanSearchSlices;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.NestedName, Probe.NoSeparator, Probe.TrailingSeparator, Probe.EmptyText,
    Probe.LeadingSeparator, Probe.LastOfEither, Probe.FirstIndex, Probe.BoundedByLength, Probe.LastIndexValue, Probe.EdgeChecks];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run()
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    // MemoryExtensions lives in System.Memory; the search intrinsic replaces its CoreLib body.
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), linkedCore },
    cases
}));
