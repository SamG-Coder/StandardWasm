using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanComparisons;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.Equal, Probe.Prefix, Probe.Suffix, Probe.Neither, Probe.Longer, Probe.EmptyRight,
    Probe.BothEmpty, Probe.Slices, Probe.Native, Probe.Ordinal];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // Only the stackalloc case uses linear memory.
    memory = run.Method.Name == nameof(Probe.Native)
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    // MemoryExtensions lives in System.Memory; the search intrinsic replaces its CoreLib body.
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), linkedCore },
    cases
}));
