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
Func<int>[] checks = [Probe.PointerAsByrefRead, Probe.PointerAsByrefWrite, Probe.CopyBlockToPointer];
// Each call that passes `ref *p` is a located -2 (was -1): the IL offset of that call in the
// Release build of the fixture.
var stops = new Dictionary<string, int> { ["PointerAsByrefRead"] = 16, ["PointerAsByrefWrite"] = 8, ["CopyBlockToPointer"] = 32 };
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The pointers address the shadow stack in linear memory.
    memory = true,
    rejection = new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, stops[run.Method.Name] } }
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
