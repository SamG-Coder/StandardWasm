using System.Reflection;
using System.Runtime.InteropServices;
using IcuInputPins;

// Stage 466 (#273, decision 0112), from Stage 413's oracle. Runs Cases.cs, compiled into this oracle with Pal
// bound to CoreLib's internal Interop.Globalization (Windows' ICU), on the 32-bit CLR. The fixture DLL
// supplies the case rows the Wasm runner compiles; the runtime directory supplies its companions.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "System.Runtime", "System.Memory", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type rows = Assembly.LoadFrom(fixture).GetType("IcuInputPins.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "Prefixes", "Suffixes", "Searches", "Comparisons", "Views", "NlsShape" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
int version = (int)typeof(object).Assembly.GetType("Interop+Globalization")!.GetMethod("GetICUVersion", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription, icuVersion = $"{version >> 24}.{(version >> 16) & 0xff}.{(version >> 8) & 0xff}.{version & 0xff}"
});
