using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using ArrayReverse;
using System.Reflection;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ReverseInts, Probe.ReverseChars, Probe.ReverseBytes, Probe.ReverseLongs, Probe.ReverseRange, Probe.ConstrainedCopyUInts];
// MemoryMarshal.GetArrayDataReference<byte> is not lowered yet (#329 lane A): a located diagnostic
// at its self-calling placeholder body in CoreLib (bundle index 5), not a run-time failure.
int byteDataReference = typeof(MemoryMarshal).GetMethods()
    .Single(m => m.Name == nameof(MemoryMarshal.GetArrayDataReference) && m.IsGenericMethodDefinition)
    .MetadataToken & 0xffffff;
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.ReverseBytes)
        ? new { status = -2, location = new[] { 5, byteDataReference, 1 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Threading.dll"), Path.Combine(runtime, "System.Runtime.Intrinsics.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
