using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using NativeFrameReceivers;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ReadOnlyMembers, Probe.MutatingMember];
// Only an argument-free member called at once on the native local takes the value receiver; Inflate(3) (a member that
// writes the slot, with an argument) stays a located -2 at its ldloca (IL 0x10), never a write lost on a copy.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["MutatingMember"] = (-2, [0, 7, 16]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The Rect locals live in native frame slots in linear memory.
    memory = true,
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
