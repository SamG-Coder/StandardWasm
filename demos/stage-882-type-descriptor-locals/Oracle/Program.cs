using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using TypeLocals;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.ComparerEquals, Probe.ComparerHash, Probe.DictionaryLookup, Probe.TypeLocal, Probe.GenericLocal];
// Strict builds of these stop past the comparer bodies at recorded sites: Type.op_Equality's call to the virtual
// Type.Equals(Type) for non-RuntimeType operands (CoreLib MethodDef 2891, IL 0x20), and Dictionary's resource lookup at
// CompareInfo.NlsCompareStringOrdinalIgnoreCase (13365, IL 0x01). verify.mjs runs them in one trapping build (Probe.All).
var stops = new System.Collections.Generic.Dictionary<string, int[]>
{
    ["ComparerEquals"] = [3, 2891, 32], ["GenericLocal"] = [3, 2891, 32], ["DictionaryLookup"] = [3, 13365, 1],
};
Func<int> all = Probe.All;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Collections.dll"), core },
    cases = checks.Select(run => new
    {
        name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
        rejection = stops.TryGetValue(run.Method.Name, out var stop) ? new { status = -2, location = stop } : null,
    }),
    all = new { name = all.Method.Name, row = all.Method.MetadataToken & 0xffffff, expected = all() },
}));
