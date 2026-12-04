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
// Graphics.DrawLines/FillRectangles' array overloads convert Span<T> (decision 0211's value span over T[]'s cells) to
// ReadOnlySpan<T> of a blittable struct, which decision 0222 types as a read-only byte view (StructByteSpan). No exact
// conversion exists between the two yet, so both stay a located -2 at the op_Implicit (IL 0x06 of the array overload).
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["PinnedPoints"] = (-2, [0, 20, 6]),
    ["PinnedBoxes"] = (-2, [0, 16, 6]),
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
