using System.Reflection;
using System.Runtime.InteropServices;
using RegistryEnumerationFixture;

// Stage 426 (lane E of #329, decision 0153). Runs Cases.cs, compiled into this oracle with Hive bound to a private
// application hive (RegLoadAppKeyW) holding the Stage 426 tree, on the 32-bit CLR. The tree is recorded too, so the
// runner builds the launch's registry snapshot from exactly what Windows enumerated.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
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
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription,
    tree = new { subKeys = Hive.SubKeys, values = Hive.Values.Select(v => new { name = v.Name, type = v.Type, value = v.Value.ToString() }) }
});
