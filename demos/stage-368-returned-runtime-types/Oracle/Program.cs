using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ReturnedRuntimeTypes;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// The helpers must keep the exact shapes from #315: a System.Type result read
// straight from a static field (ldsfld; ret) and from an argument (ldarg.0; ret).
static byte[] Il(string name) =>
    typeof(Probe).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetMethodBody()!.GetILAsByteArray()!;
byte[] stored = Il("Stored");
if (stored.Length != 6 || stored[0] != 0x7e || stored[5] != 0x2a)
    throw new InvalidDataException("Stored: expected ldsfld; ret.");
if (!Il("Pass").SequenceEqual(new byte[] { 0x02, 0x2a }))
    throw new InvalidDataException("Pass: expected ldarg.0; ret.");

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.StoredField, Probe.PassedArgument, Probe.PassedNull, Probe.DistinctTypes,
    Probe.Local, Probe.InstanceField, Probe.UpdatedField, Probe.Chained];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run()
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), linkedCore },
    cases
}));
