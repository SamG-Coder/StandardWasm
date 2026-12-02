using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
var probe = typeof(Probe);
string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string coreLib = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
var cases = new[] { nameof(Probe.VirtualIdentity), nameof(Probe.VirtualNull), nameof(Probe.DirectIdentity),
    nameof(Probe.ObjectJoin), nameof(Probe.JoinedInterfaceArgument) }.Select(name =>
{
    var method = probe.GetMethod(name)!;
    // Decision 0137: box T keeps its closed reference type, so the shared join below
    // SharedConsumer's conditional proves ISource and JoinedInterfaceArgument compiles.
    return new { name, row = method.MetadataToken & 0xffffff, expected = (int)method.Invoke(null, null)! };
});
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = probe.Assembly.Location,
    dependencies = new[] { coreLib, Path.Combine(runtime, "System.Runtime.dll") },
    cases
}));
