using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using EquatableReceivers;

// Stage 601: the x86 CLR's value for each supported probe, and for the string probes the location the
// compiler must name: the generic helper's MethodDef row and the IL offset of its `constrained.` prefix.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
int[] Constrained(string helper)
{
    MethodInfo method = typeof(Probe).GetMethod(helper, Private)!;
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    for (int i = 0; i + 1 < il.Length; i++)
        if (il[i] == 0xfe && il[i + 1] == 0x16) return [0, method.MetadataToken & 0xffffff, i];
    throw new InvalidOperationException("No constrained. prefix in " + helper);
}
object Case(Func<int> probe, string? helper = null) => helper == null
    ? new { name = probe.Method.Name, row = probe.Method.MetadataToken & 0xffffff, expected = probe() }
    : new { name = probe.Method.Name, row = probe.Method.MetadataToken & 0xffffff, expected = probe(),
        rejection = new { status = -2, location = Constrained(helper) } };
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases = new[]
    {
        Case(Probe.IntSame), Case(Probe.UIntSame), Case(Probe.IntOrder), Case(Probe.PairSame), Case(Probe.StringDirect),
        Case(Probe.StringSame, "Same"), Case(Probe.StringOrder, "Order"),
    },
}));
