using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SealedArrayCasts;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.SealedClassArrayTests, Probe.StringArrayTests, Probe.SealedArrayCast, Probe.CacheOrCreate, Probe.ClonedStringArray,
    Probe.FailedSealedArrayCast, Probe.UnsealedArrayTests];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.UnsealedArrayTests)
        ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, 0x0f } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), linkedCore },
    cases
}));
