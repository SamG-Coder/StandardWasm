using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanRangeIndex;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.LocalRange, Probe.CalledRange, Probe.FromEndRange, Probe.SpanElementRange, Probe.WritableRange,
    Probe.RangeOutOfBounds];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = run.Method.Name == "WritableRange",
    // `ref Span<char> r = ref buffer; r.Slice(1, r.Length - 2)` (C#'s constant-range lowering through a ref local)
    // stays a located method-level -2: a span local's address held in a ref local is not bound.
    rejection = run.Method.Name == "WritableRange" ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, -1 } } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
