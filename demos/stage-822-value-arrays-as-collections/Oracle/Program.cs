using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 822 (#232, swarm G4). Run on the 32-bit CLR: its runtime directory supplies the CoreLib and facade the
// Wasm runner bundles, and its results are the expected values.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "System.Runtime", "System.Collections", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Assembly assembly = Assembly.LoadFrom(fixture);
Type kernels = assembly.GetType("ValueArraysAsCollectionsFixture.Kernels", throwOnError: true)!;
var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString()
}));
