using System.Reflection;
using System.Runtime.InteropServices;
using MonitorFixture;

// Stage 417 (lane E of #329, decision 0144). Runs Cases.cs on the 32-bit CLR main thread.
// The fixture DLL supplies the case rows the Wasm runner compiles; the runtime directory its companions.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type rows = Assembly.LoadFrom(fixture).GetType("MonitorFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "NestedLocks", "EnterTakenAndExit", "TryEnterOverloads", "TryEnterArguments", "Pulses", "WaitZero" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
