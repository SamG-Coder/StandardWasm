using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using CastsAndValueStores;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.WholeValueConstructorStore, Probe.WholeValueThenField, Probe.CharElementAddress,
    Probe.UInt16ElementAddress, Probe.CastToClosedGeneric, Probe.ArrayClassTests];
// Decision 0194: `isinst System.Array` is a located diagnostic at the cast (IL 0x10 of the case
// itself, bundle index 0), not a test that rejects every array.
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.ArrayClassTests)
        ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, 0x10 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Collections.dll"),
        Path.Combine(runtime, "System.Collections.NonGeneric.dll"), linkedCore },
    cases
}));
