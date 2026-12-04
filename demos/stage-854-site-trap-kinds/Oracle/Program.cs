using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using SiteTrapKinds;

// Stage 854: the CLR's values for both receivers of each kernel, and each kernel's MethodDef row.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
object Case(string name) => new
{
    name,
    row = typeof(Kernels).GetMethod(name)!.MetadataToken & 0xffffff,
    bound = (int)typeof(Kernels).GetMethod(name)!.Invoke(null, new object[] { 0 })!,
    other = (int)typeof(Kernels).GetMethod(name)!.Invoke(null, new object[] { 1 })!
};
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Kernels).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases = new[] { Case(nameof(Kernels.HostObject)), Case(nameof(Kernels.EnumBox)), Case(nameof(Kernels.ValueRoot)) }
}));
