using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 391 (issues #274 and #329, lane E, decision 0114). Run on the 32-bit CLR: the fixture's
// DllImports read the real registry through x86 advapi32, and their results are the expected
// values. The runtime directory supplies the CoreLib and facades the Wasm runner bundles.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type registry = Assembly.LoadFrom(fixture).GetType("RegistryReadsFixture.Registry", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "UtcStandard", "UtcStandardText", "UtcDisplay", "UtcDisplayText", "AppsUseLightTheme", "CaseInsensitive",
    "Sizes", "MissingKey", "MissingValue", "ParameterErrors", "NullKey", "ClosedKey", "PredefinedKeys" })
{
    MethodInfo method = registry.GetMethod(name)!;
    cases.Add(new { name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription
}));
