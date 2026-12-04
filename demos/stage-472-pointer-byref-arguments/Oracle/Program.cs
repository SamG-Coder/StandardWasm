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
// The cases still rejected are a located -2 (was -1): the method and IL offset of the instruction
// that hands a pointer to a byref, or pins a byref parameter, in the Release build of the fixture.
// `ref *p` into a `ref int` parameter runs since Stage 808 (the callee reads and writes through
// the native address); those two cases compare the CLR's results.
static int Row(string name) => typeof(Probe).GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.MetadataToken & 0xffffff;
var stops = new Dictionary<string, (string Method, int Offset)>
{
    ["CopyBlockToPointer"] = ("CopyBlockToPointer", 32), ["CopyBlockBetweenArrays"] = ("CopyBlockBetweenArrays", 40),
    ["PinnedByrefParameter"] = ("Fill", 1)
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The pointers address the shadow stack in linear memory.
    memory = true,
    rejection = stops.TryGetValue(run.Method.Name, out var stop)
        ? new { status = -2, location = new[] { 0, Row(stop.Method), stop.Offset } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
