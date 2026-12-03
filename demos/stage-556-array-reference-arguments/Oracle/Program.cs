using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ArrayReferenceArguments;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.DirectArrays, Probe.PrimitiveArrayAsArray, Probe.ObjectArrayAsArray,
    Probe.VirtualCopyToArray, Probe.CollectionCopyTo];

// The IL offset of the first call whose callee takes System.Array or a collection interface: the
// located site of the unsupported (-2) diagnostic.
int ArrayCallOffset(MethodInfo method)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    for (int at = 0; at + 5 <= il.Length; at++)
    {
        if (il[at] != 0x28 && il[at] != 0x6f) continue; // call, callvirt
        try
        {
            if (method.Module.ResolveMethod(BitConverter.ToInt32(il, at + 1)) is MethodBase callee &&
                callee.GetParameters().Any(p => p.ParameterType == typeof(Array) || p.ParameterType == typeof(ICollection)))
                return at;
        }
        catch (ArgumentException) { }
    }
    throw new InvalidOperationException("No Array call in " + method.Name);
}

var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.DirectArrays) ? null : new
    {
        status = -2,
        location = new[] { 0, run.Method.MetadataToken & 0xffffff, ArrayCallOffset(run.Method) }
    }
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Collections.NonGeneric.dll"), core },
    cases
}));
