using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using UnsafeMemberRefs;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.AsRefWrites, Probe.AsSameLocation, Probe.GenericCalls, Probe.Offsets, Probe.AddressOrder, Probe.AsPointerRejected, Probe.AsWiderRejected,
    Probe.SixteenBitOffsets];
// Unlowered Unsafe calls are located -2, never a run-time PlatformNotSupportedException: AsPointer of a managed
// reference stops at its call (IL 0x10); As<long, int> links to CoreLib's placeholder As body (MethodDef 33647),
// which is a located -2 at IL 0.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["AsPointerRejected"] = (-2, [0, 7, 16]), ["AsWiderRejected"] = (-2, [4, 33647, 0]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = rejections.TryGetValue(run.Method.Name, out var stop) ? new { status = stop.Status, location = stop.Location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
