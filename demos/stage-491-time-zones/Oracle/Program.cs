using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using TimeZonesFixture;

// Stage 491 (lane E of #329, decision 0155). Runs Cases.cs on the 32-bit CLR for the fixed list of Windows time zone keys
// (Zone.Keys), each named explicitly, so the recording never depends on or records the machine's own zone.
if (Environment.Is64BitProcess || IntPtr.Size != 4) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("TimeZonesFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in Enumerable.Range(0, Zone.Keys.Length).SelectMany(n => new[] { $"Zone{n}_Rules", $"Zone{n}_Seasons", $"Zone{n}_Transitions" }))
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription, zones = Zone.Keys, year = Zone.Year
}));
