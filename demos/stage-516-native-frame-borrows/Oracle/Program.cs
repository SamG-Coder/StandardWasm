using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 516 (#448, #329 lane C2, decision 0165). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
// The fixture's struct and enum library sits beside it, so its signatures reach those types through TypeRefs.
var files = new List<string> { fixture, Path.Combine(Path.GetDirectoryName(fixture)!, "FrameLibrary.dll") };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type kernels = Assembly.LoadFrom(fixture).GetType("FrameBorrows.Kernels", throwOnError: true)!;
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
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString()
}));
