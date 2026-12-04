using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using ExplicitOverlayReads;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.PlainRef, Probe.GenericRef, Probe.WholeThis, Probe.WideFields, Probe.WideCopy, Probe.WideRef, Probe.WideGap, Probe.GuidParse, Probe.GuidFormats];
// Guid(string) is still a located -2. Its `ref GuidResult` now has a managed location (decision 0238, Stage 862), so the
// plain build stops later, at TryParseExactX's generic `ldobj TChar` [CoreLib 5199, IL 425]. CoreLib is bundle index 4.
// WideRef's ref struct explicit local fails as a whole (IL -1) while its local signature is read.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["WideRef"] = (-2, [0, 8, -1]),
    ["WideGap"] = (-2, [0, 15, 11]),
    ["GuidParse"] = (-2, [4, 5199, 425]),
    ["GuidFormats"] = (-2, [4, 5199, 425]),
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
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
