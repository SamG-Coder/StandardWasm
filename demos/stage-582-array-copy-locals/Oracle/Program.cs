using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ArrayCopyLocals;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.FieldToLocal, Probe.LocalToLocalWithOffsets, Probe.InitializedBytes, Probe.Booleans,
    Probe.ReassignedLocal, Probe.OverlappingSelfCopy, Probe.MismatchedElements, Probe.UnprovedLocal];
// These stay diagnosed (-2) at their Array.Copy call: the first `call` whose MemberRef (table 0x0a)
// is named Copy.
string[] diagnosed = [nameof(Probe.MismatchedElements), nameof(Probe.UnprovedLocal)];
static int CopyCall(MethodInfo method)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    for (int i = 0; i + 4 < il.Length; i++)
        if (il[i] == 0x28 && il[i + 4] == 0x0a && method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1))!.Name == "Copy") return i;
    throw new InvalidOperationException("No Array.Copy call in " + method.Name);
}
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = false,
    rejection = diagnosed.Contains(run.Method.Name)
        ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, CopyCall(run.Method) } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), linkedCore },
    cases
}));
