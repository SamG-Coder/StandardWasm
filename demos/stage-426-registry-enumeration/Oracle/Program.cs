using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using RegistryEnumerationFixture;

// Stage 426 (lane E of #329, decision 0153). Runs Cases.cs, compiled into this oracle with Hive bound to a private
// application hive (RegLoadAppKeyW) holding the Stage 426 tree, on the 32-bit CLR. The tree is recorded too, so the
// runner builds the launch's registry snapshot from exactly what Windows enumerated.
if (Environment.Is64BitProcess || IntPtr.Size != 4) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("RegistryEnumerationFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
Hive.Build();
try
{
    foreach (string name in new[] { "EnumerateKeys", "KeyEdges", "EnumerateValues", "ValueEdges", "KeyInfo" })
    {
        MethodInfo local = typeof(Cases).GetMethod(name)!;
        cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
    }
}
finally { Hive.Unload(); }
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription,
    tree = new { subKeys = Hive.SubKeys, values = Hive.Values.Select(v => new { name = v.Name, type = v.Type, value = v.Value.ToString() }) }
}));
