using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ArrayResize;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.StaticReferenceField, Probe.StaticPrimitiveField, Probe.LocalInterfaceArray, Probe.LocalShrink,
    Probe.GenericInstanceField, Probe.GenericPrimitiveField, Probe.ExactPrimitiveType, Probe.ExactReferenceType,
    Probe.StackOfStrings, Probe.StackOfInts, Probe.ConditionalSize, Probe.NegativeSize, Probe.OtherStaticInSize, Probe.StructElements];
// Decision 0191 keeps these two diagnosed (-2) at their Array.Resize call: the first call whose
// token is a MethodSpec (table 0x2b) in the method's IL.
string[] diagnosed = [nameof(Probe.OtherStaticInSize), nameof(Probe.StructElements)];
static int ResizeCall(MethodInfo method)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    for (int i = 0; i + 4 < il.Length; i++)
        if (il[i] == 0x28 && il[i + 4] == 0x2b) return i;
    throw new InvalidOperationException("No MethodSpec call in " + method.Name);
}
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = false,
    rejection = diagnosed.Contains(run.Method.Name)
        ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, ResizeCall(run.Method) } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Collections.dll"), linkedCore },
    cases
}));
