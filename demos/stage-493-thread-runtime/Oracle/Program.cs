using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ThreadRuntimeFixture;

// Stage 493 (lane E of #329, decision 0172). Runs Cases.cs on the 32-bit CLR main thread. The fixture DLL supplies the case
// rows the Wasm runner compiles; the runtime directory supplies its companions.
if (Environment.Is64BitProcess || IntPtr.Size != 4) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
// Thread resolves through the System.Threading.Thread and System.Threading facades.
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Threading.Thread", "System.Threading", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("ThreadRuntimeFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "SpinAndYield", "ThreadName", "DebuggerLog" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription
}));
