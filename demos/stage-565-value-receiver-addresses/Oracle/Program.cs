using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using ValueReceiverAddresses;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks =
[
    Probe.EqualsOnLocal, Probe.ConstructorArgumentAddress, Probe.ConstructorArgumentFieldAddress,
    Probe.OperatorOnParameterAddress, Probe.ConstructorParameterAddress, Probe.CallOnGenericClassField,
    Probe.SameAssemblyParameterAddresses, Probe.CopyOfReceiver,
    DrawingProbe.RectangleFromPointAndSize,
];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = false
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[]
    {
        typeof(ValueReceiverGeometry.Extent).Assembly.Location,
        Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Threading.dll"),
        Path.Combine(runtime, "System.Drawing.Primitives.dll"), linkedCore,
    },
    cases
}));
