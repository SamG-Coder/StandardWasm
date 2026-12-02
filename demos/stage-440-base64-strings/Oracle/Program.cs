using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Base64Strings;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ReferencePin, Probe.ReferencePinSlice, Probe.EmptyArraySpan, Probe.DefaultSpan,
    Probe.StaticTableInCallee, Probe.Padded, Probe.Long, Probe.LineBreaks];
// TypeHandle.TypeHandleOf<string> (CoreLib MethodDef 33150) at IL 0x0F, the body of the
// FastAllocateString call that allocates the result. See the README.
string[] rejected = ["Padded", "Long", "LineBreaks"];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The pins live in the instance's linear memory (decision 0105's native heap).
    memory = true,
    rejection = rejected.Contains(run.Method.Name) ? new { status = -2, location = new[] { 3, 33150, 15 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
