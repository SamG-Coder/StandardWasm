using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 412 (issues #274 and #329, lane E, decision 0124). Run on the 32-bit CLR: the fixture calls the
// real kernel32. The oracle also records the machine's own answers (user default locale name and
// preferred UI languages), which the runner gives the browser launch as its culture.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type cultureNames = Assembly.LoadFrom(fixture).GetType("CultureNamesFixture.CultureNames", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "UserDefaultName", "PreferredUILanguages" })
{
    MethodInfo method = cultureNames.GetMethod(name)!;
    cases.Add(new { name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription,
    culture = new { locale = Machine.UserDefaultLocaleName(), uiLanguages = Machine.PreferredUILanguages() },
    currentCulture = CultureInfo.CurrentCulture.Name, currentUICulture = CultureInfo.CurrentUICulture.Name
}));

static unsafe class Machine
{
    [DllImport("kernel32")] static extern int GetLocaleInfoEx(char* locale, uint type, char* data, int length);
    [DllImport("kernel32")] static extern int GetUserPreferredUILanguages(uint flags, uint* count, char* buffer, uint* size);

    public static string UserDefaultLocaleName()
    {
        char* buffer = stackalloc char[85];
        int written = GetLocaleInfoEx(null, 0x5c, buffer, 85);
        return new string(buffer, 0, written - 1);
    }

    public static string[] PreferredUILanguages()
    {
        uint count, size = 256;
        char* buffer = stackalloc char[256];
        if (GetUserPreferredUILanguages(0x8, &count, buffer, &size) == 0) throw new InvalidOperationException("GetUserPreferredUILanguages");
        return new string(buffer, 0, (int)size).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
