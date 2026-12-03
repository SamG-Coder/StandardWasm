using System.Reflection;
using System.Runtime.InteropServices;

// Stage 391 (issues #274 and #329, lane E, decision 0114). Run on the 32-bit CLR: the fixture's
// DllImports read the real registry through x86 advapi32, and their results are the expected
// values. The runtime directory supplies the CoreLib and facades the Wasm runner bundles.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type registry = Assembly.LoadFrom(fixture).GetType("RegistryReadsFixture.Registry", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "UtcStandard", "UtcStandardText", "UtcDisplay", "UtcDisplayText", "AppsUseLightTheme", "CaseInsensitive",
    "Sizes", "MissingKey", "MissingValue", "ParameterErrors", "NullKey", "ClosedKey", "PredefinedKeys" })
{
    MethodInfo method = registry.GetMethod(name)!;
    cases.Add(new { name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
