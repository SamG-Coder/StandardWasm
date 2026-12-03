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
// Still located -2 (see the README): MemoryExtensions.Split gets past its spans (Stage 647) and, with the
// separator ProbabilisticMap removed (Stage 655, decision 0214), stops in SpanHelpers.IndexOfChar (CoreLib
// MethodDef 7910) at IL 0x01, `Unsafe.As<char, short>` over its `ref char`. FrameworkName..ctor (MethodDef
// 19845) compiles its own body and, past MemoryExtensions.Contains (Stage 652) and the ProbabilisticMap, stops
// at Ordinal.EqualsIgnoreCase_Scalar (MethodDef 14333, IL 0x0E), lane A's Unsafe.AddByteOffset site.
int[] probabilisticMap = [4, 7910, 1], frameworkName = [4, 14333, 14];
var rejections = new Dictionary<string, int[]>
{
    ["SplitArray"] = probabilisticMap, ["SplitStack"] = probabilisticMap, ["SplitOverflow"] = probabilisticMap,
    ["FrameworkNameParse"] = frameworkName, ["FrameworkNameProfile"] = frameworkName,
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
