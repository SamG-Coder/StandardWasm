using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using StringInsert;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.InsertMiddle, Probe.InsertAtStart, Probe.InsertAtEnd, Probe.InsertWide, Probe.InsertIntoEmpty,
    Probe.InsertEmpty, Probe.InsertChained, Probe.RemoveMiddle, Probe.RemoveWide];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // One strict build per method shape checks where whole-program compilation stops.
    strict = run.Method.Name is "InsertMiddle" or "RemoveMiddle",
}).ToList();
Func<int> all = Probe.All;

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases,
    all = new { name = all.Method.Name, row = all.Method.MetadataToken & 0xffffff, expected = all() },
}));
