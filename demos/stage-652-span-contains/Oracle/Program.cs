using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanContains;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ContainsString, Probe.ContainsEmpty, Probe.ContainsSlice, Probe.ContainsArray, Probe.ContainsWide,
    Probe.ContainsAnyTwo, Probe.FrameworkNameParse, Probe.FrameworkNameProfile, Probe.IndexOfAnyThree, Probe.IndexOfAnySpan,
    Probe.SvCreateVowels, Probe.SvCreateDigits, Probe.SvIndexVowels, Probe.SvIndexDigits, Probe.SvMinMax, Probe.SvRange, Probe.SvSeen, Probe.SvSeenClear, Probe.SvContainsFalse, Probe.SvTypeChecks, Probe.SvBitCast];
// FrameworkName..ctor gets past Contains and, with the separator ProbabilisticMap removed (Stage 655), stops at the
// located -2 in Ordinal.EqualsIgnoreCase_Scalar (CoreLib MethodDef 14333 until Stage 668, which moved the stop to CompareInfo.NlsCompareStringOrdinalIgnoreCase [13365, IL 0x01], IL 0x0E), lane A's Unsafe.AddByteOffset site.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    // SearchValues and Contains<bool> (#232): RuntimeHelpers.IsBitwiseEquatable<T> now folds to the JIT's constant,
    // so these no longer escape with its body's InvalidOperationException. They stop at located traps instead: the
    // SearchValues cases (since Stage 821 lowers Unsafe.BitCast between same-storage and equal-width narrow primitives)
    // at IndexOfAnyAsciiSearcher.ComputeAsciiState's `initobj Vector128` (MethodDef 15033, IL 0x08), Contains<bool> at
    // the As<bool, byte> placeholder (MethodDef 33647, IL 0). A trapping build fires that named trap in Edge.
    ["SvCreateVowels"] = (-2, [4, 15033, 8]), ["SvCreateDigits"] = (-2, [4, 15033, 8]),
    ["SvIndexVowels"] = (-2, [4, 15033, 8]), ["SvIndexDigits"] = (-2, [4, 15033, 8]),
    ["SvSeen"] = (-2, [4, 33647, 0]), ["SvContainsFalse"] = (-2, [4, 33647, 0]),
    ["FrameworkNameParse"] = (-2, [4, 13365, 1]), ["FrameworkNameProfile"] = (-2, [4, 13365, 1]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = run.Method.Name is "IndexOfAnySpan" or "SvSeen" or "SvSeenClear",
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
