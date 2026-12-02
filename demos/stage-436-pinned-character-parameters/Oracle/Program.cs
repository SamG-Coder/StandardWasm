using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 436 (#329 lane A, decision 0145). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values. The oracle
// sets the environment the Wasm host's GetEnvironmentVariableW then serves.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var environment = new Dictionary<string, string>
{
    ["STANDARDWASM_436_SHORT"] = "short value",
    ["STANDARDWASM_436_LONG"] = string.Concat(Enumerable.Range(0, 30).Select(i => "segment" + i.ToString("D3") + ";")),
};
foreach (var pair in environment) Environment.SetEnvironmentVariable(pair.Key, pair.Value);
Environment.SetEnvironmentVariable("STANDARDWASM_436_MISSING", null);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type kernels = Assembly.LoadFrom(fixture).GetType("PinnedCharacterParameters.Kernels", throwOnError: true)!;
var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    // Reject* kernels run on the CLR too; the compiler must diagnose them (status -2) instead.
    bool rejected = method.Name.StartsWith("Reject", StringComparison.Ordinal);
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, rejected,
        expected = method.Invoke(null, null)!.ToString() });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, environment, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString()
}));
