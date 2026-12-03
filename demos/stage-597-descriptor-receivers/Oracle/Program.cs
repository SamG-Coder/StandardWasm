using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DescriptorReceivers;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
string[] dependencies = [Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"),
    Path.Combine(runtime, "System.Runtime.InteropServices.dll"), core];
Func<int>[] checks = [Probe.Arithmetic, Probe.DestroyPoint];

// The located site, in CoreLib (bundle index 4): Marshal.DestroyStructure(IntPtr, Type) at its
// callvirt of RuntimeType.GetUnderlyingNativeHandle on the `is RuntimeType` result.
MethodInfo destroy = typeof(Marshal).GetMethod(nameof(Marshal.DestroyStructure), [typeof(IntPtr), typeof(Type)])!;
byte[] il = destroy.GetMethodBody()!.GetILAsByteArray()!;
int site = -1;
for (int at = 0; at + 5 <= il.Length && site < 0; at++)
{
    if (il[at] != 0x6f && il[at] != 0x28) continue;
    try
    {
        if (destroy.Module.ResolveMethod(BitConverter.ToInt32(il, at + 1)) is { Name: "GetUnderlyingNativeHandle" }) site = at;
    }
    catch (ArgumentException) { }
}
if (site < 0) throw new InvalidOperationException("Expected RuntimeType.GetUnderlyingNativeHandle in Marshal.DestroyStructure.");

var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.DestroyPoint)
        ? new { status = -2, location = new[] { dependencies.Length, destroy.MetadataToken & 0xffffff, site } } : null
}).ToList();
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies,
    cases
}));
