using System.Reflection;

// Stage 570 (#329 swarm G3, decision 0186). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results (against the real kernel32) are the
// expected values.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type kernels = Assembly.LoadFrom(fixture).GetType("PinnedScalarParameters.Kernels", throwOnError: true)!;
var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    // Reject* kernels run on the CLR too; the compiler must diagnose them (status -2) instead.
    bool rejected = method.Name.StartsWith("Reject", StringComparison.Ordinal);
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, rejected,
        expected = method.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases);
