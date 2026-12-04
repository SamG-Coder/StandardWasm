#nullable enable
using System.Text.Json;
using ArrayListArguments;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] inputs = [Probe.ValueList, Probe.ReferenceCollection, Probe.NullList, Probe.CountRequiresDispatch];
var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var cases = inputs.Select(run =>
{
    int row = run.Method.MetadataToken & 0xffffff;
    // CountRequiresDispatch (ICollection<Value>.Count on a Value[]) runs SZArrayHelper<Value>.get_Count since Stage 822,
    // where it was a located -2 at its callvirt.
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
