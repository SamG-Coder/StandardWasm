using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using IntrinsicPlaceholders;
using System.Reflection;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.MemoryBarrier, Probe.BarrierLoop, Probe.ArrayDataReference, Probe.ReciprocalEstimate];
// Math.ReciprocalEstimate(double)'s CoreLib body only calls itself: located at that call (IL 0x01).
int reciprocalEstimate = typeof(Math).GetMethod("ReciprocalEstimate", [typeof(double)])!.MetadataToken & 0xffffff;
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = run.Method.Name == "ReciprocalEstimate"
        ? new { status = -2, location = new[] { 5, reciprocalEstimate, 1 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Threading.dll"), Path.Combine(runtime, "System.Runtime.Intrinsics.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
