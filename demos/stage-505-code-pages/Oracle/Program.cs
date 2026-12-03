using System.Reflection;
using System.Runtime.InteropServices;
using CodePagesFixture;

// Stage 505 (lane E of #329, decision 0173). Runs Cases.cs on the 32-bit CLR against the real kernel32. The fixture DLL supplies
// the case rows the Wasm runner compiles; the runtime directory supplies its companions.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type rows = Assembly.LoadFrom(fixture).GetType("CodePagesFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "Utf8Encode", "Utf8Errors", "Utf8Decode", "SingleByteDecode", "SingleByteEncode" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
