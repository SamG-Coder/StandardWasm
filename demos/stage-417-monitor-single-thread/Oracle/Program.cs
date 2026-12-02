using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using MonitorFixture;

// Stage 417 (lane E of #329, decision 0144). Runs Cases.cs on the 32-bit CLR main thread.
// The fixture DLL supplies the case rows the Wasm runner compiles; the runtime directory its companions.
if (Environment.Is64BitProcess || IntPtr.Size != 4) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("MonitorFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "NestedLocks", "EnterTakenAndExit", "TryEnterOverloads", "TryEnterArguments", "Pulses", "WaitZero" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription
}));
