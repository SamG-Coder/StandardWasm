using System.Runtime.InteropServices;
using System.Text.Json;
using InitAccessors;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.ObjectInitializer, Probe.GenericStructSetter];
int setter = typeof(Handle<>).GetProperty(nameof(Handle<int>.Value))!.SetMethod!.MetadataToken & 0xffffff;
var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    // The struct setter's own body: a value-type method writing through its receiver.
    rejection = run.Method.Name == nameof(Probe.GenericStructSetter)
        ? new { status = -2, location = new[] { 0, setter, 0 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases
}));
