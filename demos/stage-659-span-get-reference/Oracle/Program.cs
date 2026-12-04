using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanReferences;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.CharArray, Probe.StringChars, Probe.StackChars, Probe.Bytes, Probe.Ints, Probe.ReadOnlyInts, Probe.EmptySlice,
    Probe.CharArrayRanges, Probe.IntArrayRanges, Probe.Bools, Probe.ArrayTails, Probe.SpansFromReferences, Probe.CountedDigits, Probe.SpansToArrays, Probe.CharacterMoves];
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    // CountDigits now compiles; ulong.TryFormat stops next in Number.TryUInt64ToDecStr (MethodDef 6969, IL 0x22),
    // which pins the span's reference into a char* (compiler-structure's Number rows).
    ["CountedDigits"] = (-2, [4, 6969, 34]),
    // string.CopyTo's argument checks reach CompareInfo.NlsCompareStringOrdinalIgnoreCase (MethodDef 13365, IL 0x01) in a
    // strict build; the copies themselves run (a trapping build matches the CLR in Edge).
    ["CharacterMoves"] = (-2, [4, 13365, 1]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // stackalloc'd spans are native views in linear memory.
    memory = run.Method.Name is "StackChars" or "Ints" or "SpansFromReferences" or "CountedDigits" or "SpansToArrays",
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
