using System.Reflection;

// Stage 811 (#329 lane A). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Collections", "System.Threading", "System.Private.CoreLib");
Type kernels = Assembly.LoadFrom(fixture).GetType("TypeIsInterface.Kernels", throwOnError: true)!;
var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    bool trapped = false;
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, trapped,
        expected = method.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases);
