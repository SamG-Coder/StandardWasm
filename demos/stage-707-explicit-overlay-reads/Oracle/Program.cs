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
// Guid(string) [CoreLib 5179] is still a located -2. The overlay read covers GuidResult.ToGuid, but the ldloca.s 0 at
// IL 0x19, `ref GuidResult` into TryParseGuid<char>, needs a managed location of an explicit-layout value, which
// ValueOperands doesn't offer (locationAvailable is false for explicit values). The linker reports it at the ctor's
// stobj (IL 0x29) after NativeFrameWasm.BorrowConsumedAt remaps the stop. CoreLib is bundle index 4.
// WideRef's ref struct explicit local fails as a whole (IL -1) while its local signature is read.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["WideRef"] = (-2, [0, 8, -1]),
    ["WideGap"] = (-2, [0, 15, 11]),
    ["GuidParse"] = (-2, [4, 5179, 41]),
    ["GuidFormats"] = (-2, [4, 5179, 41]),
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
