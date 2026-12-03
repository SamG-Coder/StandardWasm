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
// Still located -2 (see the README): MemoryExtensions.Split gets past its spans (Stage 647) and stops in
// ProbabilisticMap..ctor (CoreLib MethodDef 15178) at IL 0x3b, a field ldflda stored to a byref local (#605).
// FrameworkName..ctor (MethodDef 19845) compiles its own body and first reaches MemoryExtensions.Contains<char>
// (MethodDef 6509), whose Unsafe.As<char, short> over MemoryMarshal.GetReference (IL 0x40) is unsupported.
int[] probabilisticMap = [4, 15178, 59], contains = [4, 6509, 64];
var rejections = new Dictionary<string, int[]>
{
    ["SplitArray"] = probabilisticMap, ["SplitStack"] = probabilisticMap, ["SplitOverflow"] = probabilisticMap,
    ["FrameworkNameParse"] = contains, ["FrameworkNameProfile"] = contains,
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
