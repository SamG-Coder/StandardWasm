using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using UnrepresentedFields;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.Supported, Probe.GenericInstanceField];

// The IL offset of the first field access (ldfld/ldflda/stfld) that names Box<T>.State.
int StateAccess(MethodInfo method)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    for (int at = 0; at + 5 <= il.Length; at++)
    {
        if (il[at] != 0x7b && il[at] != 0x7c && il[at] != 0x7d) continue;
        try
        {
            if (method.Module.ResolveField(BitConverter.ToInt32(il, at + 1)) is { Name: "State" }) return at;
        }
        catch (ArgumentException) { }
    }
    throw new InvalidOperationException("No State access in " + method.Name);
}

var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.GenericInstanceField)
        ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, StateAccess(run.Method) } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases
}));
