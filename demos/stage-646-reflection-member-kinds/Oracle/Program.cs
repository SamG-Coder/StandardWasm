// Stage 646 (#329 lane C2). Run on the 32-bit CLR: its runtime directory supplies the CoreLib and facades
// the Wasm runner bundles, and its results are the expected values.
using System.Runtime.InteropServices;
using System.Text.Json;

OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
List<string> files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Collections",
    "System.Private.CoreLib");
List<object> kernels = OracleSupport.KernelCases(fixture, "MemberKinds.Kernels");
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases = kernels, runtime = Environment.Version.ToString(),
    process = RuntimeInformation.ProcessArchitecture.ToString()
}));
