using System.Reflection;
using System.Runtime.InteropServices;

// Stage 392 (issues #274 and #329, lane E, decision 0118). Run on the 32-bit CLR: the fixture's
// DllImports call the real x86 advapi32 event tracing API, and their results are the expected
// values. The runtime directory supplies the CoreLib and facades the Wasm runner bundles.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type tracing = Assembly.LoadFrom(fixture).GetType("EventTracingFixture.Tracing", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "RegisterWriteUnregister", "WriteToClosedHandle", "SetTraits", "ActivityIds", "CreatedActivityIds",
    "InvalidActivityControl", "RegisterErrors" })
{
    MethodInfo method = tracing.GetMethod(name)!;
    cases.Add(new { name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
