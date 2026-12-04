using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using PaintSpanPins;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.DictionaryOut, Probe.PinnedPoints, Probe.PinnedBoxes];
// Stage 861 (decision 0222 amendment) converts Span<T> to ReadOnlySpan<T> over T[]'s struct cells and pins it read-only when the
// pointer is only read in place or handed to an allowlisted native input. Here the pointer goes to a managed method (ReadPoints,
// ReadBoxes) that nothing proves read-only, so the span overload's pin stays a located -2 at its first instruction.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["PinnedPoints"] = (-2, [0, 14, 0]),
    ["PinnedBoxes"] = (-2, [0, 15, 0]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    rejection = rejections.TryGetValue(run.Method.Name, out var stop) ? new { status = stop.Status, location = stop.Location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), Path.Combine(runtime, "System.Collections.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
