using System.Reflection;
using System.Runtime.InteropServices;
using EventPipeFixture;

// Stage 481 (lane E of #329, decision 0140). Runs Cases.cs, compiled into this oracle with Pipe bound to
// CoreLib's internal EventPipeInternal (the CLR's own EventPipe, no session attached), on the 32-bit CLR.
// The fixture DLL supplies the case rows the Wasm runner compiles; the runtime directory its companions.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type rows = Assembly.LoadFrom(fixture).GetType("EventPipeFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "ProviderLifecycle", "ProviderNames", "Events", "ActivityBasics", "ActivityCreate",
    "ActivityInvalid", "ActivityIsolation" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
