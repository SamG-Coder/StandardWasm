using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using PointerReturns;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.ManagedReturn, Probe.PointerReturn];
// The located site: Deref's `ret`, which returns the native address as `ref int`.
MethodInfo deref = typeof(Probe).GetMethod("Deref", BindingFlags.NonPublic | BindingFlags.Static)!;
byte[] il = deref.GetMethodBody()!.GetILAsByteArray()!;
int ret = Array.LastIndexOf(il, (byte)0x2a);
var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.PointerReturn)
        ? new { status = -2, location = new[] { 0, deref.MetadataToken & 0xffffff, ret } } : null
}).ToList();
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"), core },
    cases
}));
