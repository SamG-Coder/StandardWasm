using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Base64Strings;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ReferencePin, Probe.ReferencePinSlice, Probe.EmptyArraySpan, Probe.DefaultSpan,
    Probe.StaticTableInCallee, Probe.Padded, Probe.Long, Probe.LineBreaks];
// Ordinal.EqualsIgnoreCase_Scalar (CoreLib MethodDef 14333; past it since Stage 668, the stop is CompareInfo.NlsCompareStringOrdinalIgnoreCase, MethodDef 13365, IL 0x01;) at IL 0x0E: SR.Format's static constructor
// reads an AppContext switch with bool.TryParse, whose string search compiles through SearchValues
// (ProbabilisticMapState's ReadOnlySpan<char>* field is null-only since Stage 557) to the ordinal
// ignore-case compare and its Unsafe.AddByteOffset<ushort>. See the README.
string[] rejected = ["Padded", "Long", "LineBreaks"];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The pins live in the instance's linear memory (decision 0105's native heap).
    memory = true,
    rejection = rejected.Contains(run.Method.Name) ? new { status = -2, location = new[] { 3, 13365, 1 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
