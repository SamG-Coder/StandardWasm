using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using UnrepresentedFields;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.Supported, Probe.GenericInstanceField, Probe.NullPointerField, Probe.SpanAddressDiagnostic];

// The IL offset of the `ldloca.s` that takes the span local's address (the first 0x12 opcode).
int SpanAddress(MethodInfo method)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    int at = Array.IndexOf(il, (byte)0x12);
    return at >= 0 ? at : throw new InvalidOperationException("No ldloca.s in " + method.Name);
}

var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    // A ReadOnlySpan<char>* field holds only null; taking a span local's address for it is a located -2.
    rejection = run.Method.Name == nameof(Probe.SpanAddressDiagnostic)
        ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, SpanAddress(run.Method) } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases
}));
