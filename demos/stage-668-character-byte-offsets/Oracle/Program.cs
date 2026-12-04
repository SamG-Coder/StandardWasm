using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using CharacterByteOffsets;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.EqualEvenLength, Probe.EqualOddLength, Probe.DifferAtPair, Probe.DifferAtTail, Probe.OneUnit,
    Probe.Empty, Probe.NotLetters, Probe.DifferentLengths];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // One strict build checks where whole-program compilation stops.
    strict = run.Method.Name is "EqualEvenLength",
}).ToList();
Func<int> all = Probe.All, pairs = Probe.Pairs;

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases,
    all = new { name = all.Method.Name, row = all.Method.MetadataToken & 0xffffff, expected = all() },
    pairs = new { name = pairs.Method.Name, row = pairs.Method.MetadataToken & 0xffffff, expected = pairs() },
}));
