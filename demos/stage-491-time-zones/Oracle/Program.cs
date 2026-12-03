using System.Reflection;
using System.Runtime.InteropServices;
using TimeZonesFixture;

// Stage 491 (lane E of #329, decision 0155). Runs Cases.cs on the 32-bit CLR for the fixed list of Windows time zone keys
// (Zone.Keys), each named explicitly, so the recording never depends on or records the machine's own zone.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type rows = Assembly.LoadFrom(fixture).GetType("TimeZonesFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in Enumerable.Range(0, Zone.Keys.Length).SelectMany(n => new[] { $"Zone{n}_Rules", $"Zone{n}_Seasons", $"Zone{n}_Transitions" }))
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription, zones = Zone.Keys, year = Zone.Year
});
