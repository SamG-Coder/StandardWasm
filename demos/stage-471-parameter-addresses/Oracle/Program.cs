using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ParameterAddresses;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.IntParameter, Probe.IntWriteBack, Probe.StructParameter, Probe.StructWriteBack,
    Probe.LongParameter, Probe.WideParameter, Probe.AddressPassedToCallee, Probe.InstanceMethodParameter,
    Probe.CallerUnchanged, Probe.FloatParameter];
static int Row(string name) => typeof(Probe).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.MetadataToken & 0xffffff;
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // Address-taken parameters live in the shadow stack in linear memory.
    memory = true,
    // Record 0 of ReadFloat: the ldarga whose address escapes as float*.
    rejection = run.Method.Name == "FloatParameter" ? new { status = -2, location = new[] { 0, Row("ReadFloat"), 0 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
