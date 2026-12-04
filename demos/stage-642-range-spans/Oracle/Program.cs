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
// Still located -2 (see the README): MemoryExtensions.Split gets past its spans (Stage 647), the separator
// ProbabilisticMap (Stage 655, decision 0216), the span substring search (Stage 665) and SharedArrayPool<int>.Return,
// and stops at the MemoryMarshal.GetArrayDataReference body (CoreLib MethodDef 31670, IL 1), a span-internals body
// (#232, G1's row). It stopped at the Unsafe.As<TFrom, TTo> placeholder (MethodDef 33647, IL 0) until Stage 801
// (2cfa26e0) compiled SharedArrayPool's Interlocked.Exchange<bool>, which lets the strict build go further first. FrameworkName..ctor (MethodDef
// 19845) compiles its own body and, past MemoryExtensions.Contains (Stage 652) and the ProbabilisticMap, stops
// at CompareInfo.NlsCompareStringOrdinalIgnoreCase (MethodDef 13365, IL 0x01), the non-ASCII fallback past
// Ordinal.EqualsIgnoreCase_Scalar (MethodDef 14333, IL 0x0E until Stage 668).
int[] probabilisticMap = [4, 31670, 1], frameworkName = [4, 13365, 1];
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
