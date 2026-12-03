using System.Reflection;

// Stage 220 (issue #256, decision 0091). The fixture's dependency is bundled after it. Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]), dependency = Path.GetFullPath(args[2]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture, dependency };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type kernels = Assembly.LoadFrom(fixture).GetType("ReferencedDelegateFixture.Kernels", throwOnError: true)!;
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
