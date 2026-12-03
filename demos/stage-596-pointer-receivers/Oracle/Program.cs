using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using PointerReceivers;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
string[] dependencies = [Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"),
    Path.Combine(runtime, "System.Runtime.InteropServices.dll"), core];
Func<int>[] checks = [Probe.ValueCall, Probe.StructureToPointer];

// The located site, in CoreLib (bundle index 4): Marshal.StructureToPtr(object, IntPtr, bool) at its
// call of MethodTable.get_HasInstantiation on the MethodTable* receiver.
MethodInfo structureToPtr = typeof(Marshal).GetMethod(nameof(Marshal.StructureToPtr),
    [typeof(object), typeof(IntPtr), typeof(bool)])!;
byte[] il = structureToPtr.GetMethodBody()!.GetILAsByteArray()!;
int site = -1;
for (int at = 0; at + 5 <= il.Length && site < 0; at++)
{
    if (il[at] != 0x28) continue;
    try
    {
        if (structureToPtr.Module.ResolveMethod(BitConverter.ToInt32(il, at + 1)) is { Name: "get_HasInstantiation" }) site = at;
    }
    catch (ArgumentException) { }
}
if (site < 0) throw new InvalidOperationException("Expected MethodTable.get_HasInstantiation in Marshal.StructureToPtr.");

var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.StructureToPointer)
        ? new { status = -2, location = new[] { dependencies.Length, structureToPtr.MetadataToken & 0xffffff, site } } : null
}).ToList();
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies,
    cases
}));
