using System.Text.Json;
using EnumBoxes;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] inputs = [Probe.NominalType, Probe.AllocationIdentity, Probe.CompatibleUnbox, Probe.IncompatibleUnbox,
    Probe.NarrowAndWide, Probe.CoreInterface, Probe.NullUnbox, Probe.VirtualToString];
var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var cases = inputs.Select(run =>
{
    int row = run.Method.MetadataToken & 0xffffff;
    // Stage 900: VirtualToString's root Object.ToString on the boxed enum prints its name through a synthesized formatter,
    // so every case is an ordinary CLR comparison.
    object? rejection = null;
    return new { name = run.Method.Name, row, expected = run(), rejection };
});
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"),
        Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? typeof(object).Assembly.Location },
    cases
}));
