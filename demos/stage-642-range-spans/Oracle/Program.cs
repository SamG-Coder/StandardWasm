using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using RangeSpans;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ArrayRanges, Probe.StackRanges, Probe.StackDefault, Probe.ReadElement, Probe.SplitArray, Probe.SplitStack,
    Probe.SplitOverflow, Probe.FrameworkNameParse, Probe.FrameworkNameProfile];
// Still located -2 (see the README): MemoryExtensions.Split (CoreLib MethodDef 6685) stops at IL 0x0F, a default
// ReadOnlySpan<string>; FrameworkName..ctor (MethodDef 19845) now passes its Span<Range> and stops at IL 0x6C,
// C#'s ReadOnlySpan<char>[Range] lowering.
var rejections = new Dictionary<string, int[]>
{
    ["SplitArray"] = [4, 6685, 15], ["SplitStack"] = [4, 6685, 15], ["SplitOverflow"] = [4, 6685, 15],
    ["FrameworkNameParse"] = [4, 19845, 108], ["FrameworkNameProfile"] = [4, 19845, 108],
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // Decision 0211: stackalloc'd value spans are GC vectors, so no case imports linear memory.
    memory = false,
    rejection = rejections.TryGetValue(run.Method.Name, out int[]? location) ? new { status = -2, location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
