using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 414 (issues #274 and #329, lane E, decision 0127). Run on the 32-bit CLR: the fixture calls the
// real kernel32 FormatMessageW. The oracle also records the system message text for the codes the
// browser's table carries (system-messages.mjs, regenerated with STANDARDWASM_RECORD_MESSAGES=1), so the
// runner can check that the checked-in table still matches this Windows.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type messages = Assembly.LoadFrom(fixture).GetType("FormatMessageFixture.FormatMessage", throwOnError: true)!;
var cases = new List<object>();
foreach (string name in new[] { "FileErrors", "SharingErrors", "ParameterErrors", "NameErrors", "SystemErrors", "WindowErrors",
    "ResourceErrors", "FileFormatErrors", "Failures" })
{
    MethodInfo method = messages.GetMethod(name)!;
    cases.Add(new { name, row = method.MetadataToken & 0xffffff, expected = method.Invoke(null, null)!.ToString() });
}
// The system error codes the WinForms startup and CoreLib exception paths raise (decision 0127).
uint[] codes = { 0, 1, 2, 3, 4, 5, 6, 8, 13, 14, 15, 21, 32, 33, 53, 80, 87, 111, 112, 122, 123, 145, 161, 183, 206, 232, 267,
    995, 1006, 1060, 1168, 1223, 1400, 1460, 1813, 1814, 14001, 0x8007000E };
var table = new SortedDictionary<string, string>();
foreach (uint code in codes) table[code.ToString()] = System.Text.Format.Message(code);
// Which ids 0..20000 have a system message at all, as [first, last] ranges (no text): an id outside the
// table but inside these ranges is diagnosed by the browser rather than reported as missing.
var ranges = new List<uint[]>();
for (uint id = 0; id <= 20000; id++)
{
    if (!System.Text.Format.Exists(id)) continue;
    if (ranges.Count > 0 && ranges[^1][1] == id - 1) ranges[^1][1] = id; else ranges.Add(new[] { id, id });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription, uiCulture = System.Globalization.CultureInfo.CurrentUICulture.Name, messages = table, messageRanges = ranges
}));

namespace System.Text
{
    static unsafe class Format
    {
        [DllImport("kernel32", SetLastError = true)]
        static extern int FormatMessageW(int flags, IntPtr source, uint messageId, int languageId, char* buffer, int size, IntPtr arguments);

        public static bool Exists(uint code)
        {
            char* buffer = stackalloc char[2048];
            return FormatMessageW(0x200 | 0x1000 | 0x2000, IntPtr.Zero, code, 0, buffer, 2048, IntPtr.Zero) > 0;
        }

        // The exact text FormatMessageW writes with CoreLib's flags, trailing CR LF included.
        public static string Message(uint code)
        {
            char* buffer = stackalloc char[256];
            int length = FormatMessageW(0x200 | 0x1000 | 0x2000, IntPtr.Zero, code, 0, buffer, 256, IntPtr.Zero);
            if (length == 0) throw new InvalidOperationException("No system message for " + code + ": " + Marshal.GetLastWin32Error());
            return new string(buffer, 0, length);
        }
    }
}
