using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using IcuGlobalizationFixture;

// Stage 413 (#206, lane E of #329, decision 0123). Runs Cases.cs, compiled into this oracle with Pal
// bound to CoreLib's internal Interop.Globalization (Windows' ICU), on the 32-bit CLR. The fixture DLL
// supplies the case rows the Wasm runner compiles; the runtime directory supplies its companions.
if (Environment.Is64BitProcess || IntPtr.Size != 4) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type rows = Assembly.LoadFrom(fixture).GetType("IcuGlobalizationFixture.Cases", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "LocaleName", "LocaleStrings", "DisplayNames", "LanguageNames", "CountryNames", "LocaleNumbers",
    "Collation", "Casing", "NormalizationAndIdna" })
{
    MethodInfo local = typeof(Cases).GetMethod(name)!;
    cases.Add(new { name, row = rows.GetMethod(name)!.MetadataToken & 0xffffff, expected = local.Invoke(null, null)!.ToString() });
}
int version = (int)typeof(object).Assembly.GetType("Interop+Globalization")!.GetMethod("GetICUVersion", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription, icuVersion = $"{version >> 24}.{(version >> 16) & 0xff}.{(version >> 8) & 0xff}.{version & 0xff}"
}));
