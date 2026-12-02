using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using PointerByrefArguments;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.PointerAsByrefRead, Probe.PointerAsByrefWrite, Probe.CopyBlockToPointer, Probe.CopyBlockBetweenArrays,
    Probe.PinnedByrefParameter];
// Each case is a located -2 (was -1): the method and IL offset of the instruction that hands a
// pointer to a byref, or pins a byref parameter, in the Release build of the fixture.
static int Row(string name) => typeof(Probe).GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.MetadataToken & 0xffffff;
var stops = new Dictionary<string, (string Method, int Offset)>
{
    ["PointerAsByrefRead"] = ("PointerAsByrefRead", 16), ["PointerAsByrefWrite"] = ("PointerAsByrefWrite", 8),
    ["CopyBlockToPointer"] = ("CopyBlockToPointer", 32), ["CopyBlockBetweenArrays"] = ("CopyBlockBetweenArrays", 40),
    ["PinnedByrefParameter"] = ("Fill", 1)
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The pointers address the shadow stack in linear memory.
    memory = true,
    rejection = new { status = -2, location = new[] { 0, Row(stops[run.Method.Name].Method), stops[run.Method.Name].Offset } }
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
