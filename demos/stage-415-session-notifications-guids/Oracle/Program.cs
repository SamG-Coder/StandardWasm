using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 415 (#274, lane E of #329, decision 0129). Run on the 32-bit CLR (record with
// STANDARDWASM_RECORD_ORACLE=1): a hidden STATIC window, never shown, then a fixed script of
// session-notification and GUID calls through the fixture, recording each result and last error. The
// browser replays the script on a guest window of the launch's window state.
if (Environment.Is64BitProcess) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");

nint window = Native.CreateWindowExW(0, "STATIC", "w1", 0, 0, 0, 10, 10, 0, 0, 0, 0);
if (window == 0) throw new InvalidOperationException("Could not create the hidden window.");
var windows = new Dictionary<string, nint> { ["w1"] = window, ["zero"] = 0 };

string[][] script =
[
    ["unregister", "zero"],
    ["unregister", "w1"],
    ["register", "w1", "0"],
    ["unregister", "w1"],
    ["unregister", "w1"],
    ["register", "w1", "1"],
    ["unregister", "w1"],
    ["register", "zero", "0"],
    ["newGuidShape"], ["newGuidShape"], ["distinctAndNull"],
    ["destroyWindow", "w1"],
    ["unregister", "w1"],
    ["register", "w1", "0"],
];

var operations = new List<object>();
foreach (string[] step in script)
{
    string kind = step[0];
    SessionGuids.SetSavedError(789);
    int value = kind switch
    {
        "unregister" => SessionGuids.Unregister(windows[step[1]]),
        "register" => SessionGuids.Register(windows[step[1]], int.Parse(step[2])),
        "newGuidShape" => SessionGuids.NewGuidShape(),
        "distinctAndNull" => SessionGuids.DistinctAndNull(),
        "destroyWindow" => Native.DestroyWindow(windows[step[1]]),
        _ => throw new InvalidOperationException(kind),
    };
    int error = kind is "unregister" or "register" ? SessionGuids.SavedError() : 0;
    operations.Add(new { kind, args = step[1..], expected = new { value, error } });
}
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    clr = Environment.Version.ToString(), os = RuntimeInformation.OSDescription,
    architecture = RuntimeInformation.ProcessArchitecture.ToString(), operations
}));

static class Native
{
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int width,
        int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32")] internal static extern int DestroyWindow(nint window);
}
