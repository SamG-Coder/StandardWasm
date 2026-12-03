using System.Reflection;
using System.Runtime.InteropServices;
using IcuGlobalizationFixture;

// Stage 413 (#206, lane E of #329, decision 0123). Runs Cases.cs, compiled into this oracle with Pal
// bound to CoreLib's internal Interop.Globalization (Windows' ICU), on the 32-bit CLR. The fixture DLL
// supplies the case rows the Wasm runner compiles; the runtime directory supplies its companions.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type rows = Assembly.LoadFrom(fixture).GetType("IcuGlobalizationFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "LocaleName", "LocaleStrings", "DisplayNames", "LanguageNames", "CountryNames", "LocaleNumbers",
    "Collation", "Casing", "NormalizationAndIdna" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
int version = (int)typeof(object).Assembly.GetType("Interop+Globalization")!.GetMethod("GetICUVersion", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription, icuVersion = $"{version >> 24}.{(version >> 16) & 0xff}.{(version >> 8) & 0xff}.{version & 0xff}"
});
