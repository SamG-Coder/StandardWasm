using System.Reflection;

// Stage 164 (issue #256, decision 0088). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Private.CoreLib");
Type kernels = Assembly.LoadFrom(fixture).GetType("DelegateFixture.Kernels", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "CachedLambda", "CachedLambdaTwice", "CachedLambdaInTry", "StaticMethodGroup",
    "StaticInStaticField", "StaticInInstanceField", "StaticEventHandler", "MixedTargets", "NullDelegateInvoke",
    "NullInstanceTargetRejected", "NullTargetFaultsOnUse" })
{
    MethodInfo method = kernels.GetMethod(name)!;
    cases.Add(new { name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases);
