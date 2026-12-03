using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using AsciiChangeCase;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.UpperDone, Probe.LowerDone, Probe.UpperInvalidShort, Probe.UpperInvalidLong, Probe.LowerInvalidLong, Probe.UpperTooSmall, Probe.UpperTooSmallInvalid, Probe.LowerEmptyDestination, Probe.UpperEmptySource, Probe.NativeDestination, Probe.Overlapping, Probe.DisjointSlices, Probe.EmptyOverlap, Probe.UpperInPlace, Probe.LowerInPlaceDone];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = run.Method.Name == nameof(Probe.NativeDestination)
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), linkedCore },
    cases
}));
