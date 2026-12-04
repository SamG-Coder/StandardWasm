using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

// Stage 809 (#232, lane C3b). Run on the 32-bit CLR: the fixture calls the real kernel32. The oracle also records
// this machine's NLS answers for en-US, with user overrides, for every LCType CoreLib's CultureData can ask
// (its LocaleStringData, LocaleGroupingData and LocaleNumberData enums, read from the running CoreLib). The
// runner checks the checked-in table (nls-locale-data.mjs) still matches; STANDARDWASM_RECORD_NLS=1 rewrites it.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
var cases = OracleSupport.KernelCases(fixture, "NlsUserOverridesFixture.UserOverrides");

uint[] EnumValues(params string[] names) => names.SelectMany(name =>
    typeof(object).Assembly.GetType("System.Globalization.CultureData+" + name, throwOnError: true)!
        .GetFields(BindingFlags.Static | BindingFlags.Public).Select(field => Convert.ToUInt32(field.GetValue(null)))).ToArray();
Type kernels = Assembly.LoadFrom(fixture).GetType("NlsUserOverridesFixture.UserOverrides", throwOnError: true)!;
uint[] Listed(string field) => (uint[])kernels.GetField(field)!.GetValue(null)!;
uint[] stringTypes = EnumValues("LocaleStringData", "LocaleGroupingData"), numberTypes = EnumValues("LocaleNumberData");
// The fixture's lists must be exactly CoreLib's distinct LCTypes, so the cases cover every value the host answers.
bool Same(uint[] listed, uint[] values) => listed.Order().SequenceEqual(values.Distinct().Order());
if (!Same(Listed("StringTypes"), stringTypes) || !Same(Listed("NumberTypes"), numberTypes))
    throw new InvalidOperationException("The fixture's LCType lists differ from this CoreLib's CultureData enums.");

const string locale = "en-US";
var strings = new SortedDictionary<string, object>(StringComparer.Ordinal);
foreach (uint type in stringTypes.Distinct()) strings["0x" + type.ToString("x")] = Nls.Text(locale, type);
var numbers = new SortedDictionary<string, object>(StringComparer.Ordinal);
foreach (uint type in numberTypes.Distinct()) numbers["0x" + type.ToString("x")] = Nls.Number(locale, type);
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription,
    userDefault = CultureInfo.CurrentCulture.Name,
    nls = new Dictionary<string, object> { [locale] = new { strings, numbers } }
});

static unsafe class Nls
{
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern int GetLocaleInfoEx(string locale, uint type, void* data, int length);

    // CultureData.GetLocaleInfoEx's shape: a 530-unit buffer, the text up to its NUL. A failure records the error.
    public static object Text(string locale, uint type)
    {
        char* buffer = stackalloc char[530];
        int written = GetLocaleInfoEx(locale, type, buffer, 530);
        if (written <= 0) return new { error = Marshal.GetLastWin32Error() };
        return new { text = new string(buffer) };
    }

    // CultureData.GetLocaleInfoExInt's shape: LOCALE_RETURN_NUMBER into an int, cch 4.
    public static object Number(string locale, uint type)
    {
        int value = 0;
        int written = GetLocaleInfoEx(locale, type | 0x20000000, &value, 4);
        if (written <= 0) return new { error = Marshal.GetLastWin32Error() };
        return new { value, written };
    }
}
