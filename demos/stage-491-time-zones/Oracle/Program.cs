using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using TimeZonesFixture;

// Stage 491 (lane E of #329, decision 0155). Runs Cases.cs on the 32-bit CLR in the machine's time zone and records that
// zone's Windows key and the IANA id Windows maps it to, so the runner pins Edge to the same zone.
if (Environment.Is64BitProcess || IntPtr.Size != 4) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("TimeZonesFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "Dynamic", "RuleDates", "Legacy", "Conversions", "TransitionHours" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
string key = TimeZoneInfo.Local.Id;
if (!TimeZoneInfo.TryConvertWindowsIdToIanaId(key, out string? iana)) throw new InvalidOperationException("No IANA id for " + key);
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription, windowsZone = key, ianaZone = iana
}));
