using System.Reflection;
using System.Runtime.InteropServices;
using CrossAssemblyPointeesFixture;

// Stage 535 (lane E of #329). Runs Cases.cs on the 32-bit CLR against the real DLLs. The fixture DLL supplies the case rows
// the Wasm runner compiles; its CrossAssemblyTypes companion and the runtime directory supply the rest.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture, Path.Combine(Path.GetDirectoryName(fixture)!, "CrossAssemblyTypes.dll") };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("CrossAssemblyPointeesFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "GuidPointer", "RectPointer", "CounterPointer", "LocalPointeeWithForeignField", "FunctionPointerFieldFrame" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
