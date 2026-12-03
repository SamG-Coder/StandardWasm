// Stage 643 (#329 lane C2). Run on the 32-bit CLR: its runtime directory supplies the CoreLib and facades
// the Wasm runner bundles, and its results are the expected values.
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
List<string> files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Collections",
    "System.Private.CoreLib");
List<object> kernels = OracleSupport.KernelCases(fixture, "DispatchReceivers.Kernels");

// Each trapping receiver site is one exported method taking `which`; record the CLR's value for each receiver.
Type receivers = Assembly.LoadFrom(fixture).GetType("DispatchReceivers.Receivers", throwOnError: true)!;
var sites = new List<object>();
foreach (MethodInfo method in receivers.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    var values = Enumerable.Range(0, 4).Select(which => (int)method.Invoke(null, new object[] { which })!).ToArray();
    sites.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, values });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases = kernels, sites, runtime = Environment.Version.ToString(),
    process = RuntimeInformation.ProcessArchitecture.ToString()
}));
