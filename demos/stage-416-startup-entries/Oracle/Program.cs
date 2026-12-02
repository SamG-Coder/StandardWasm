using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 416 (lane E of #329, decision 0142). Run on the 32-bit CLR (record with
// STANDARDWASM_RECORD_ORACLE=1; the runner sets DOTNET_PROCESSOR_COUNT=1, the launch's one processor):
// a fixed script through the fixture on an STA thread with a hidden EDIT window, never shown, recording
// each result and last error. The browser replays the script on a guest window of the launch's state.
if (Environment.Is64BitProcess) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
if (Environment.ProcessorCount != 1) throw new InvalidOperationException("Record with DOTNET_PROCESSOR_COUNT=1.");
// WinForms calls SHAutoComplete on its STA UI thread; run the script on one.
string output = args[0];
var sta = new Thread(Record);
sta.SetApartmentState(ApartmentState.STA);
sta.Start();
sta.Join();

void Record()
{
nint edit = Native.CreateWindowExW(0, "EDIT", "e1", 0, 0, 0, 100, 20, 0, 0, 0, 0);
if (edit == 0) throw new InvalidOperationException("Could not create the hidden EDIT window.");
var windows = new Dictionary<string, nint> { ["e1"] = edit, ["zero"] = 0 };

string[][] script =
[
    ["processorCount"],
    ["background"],
    ["codePage", "65001"], ["codePage", "1252"], ["codePage", "437"], ["codePage", "20127"], ["codePage", "28591"],
    ["codePage", "1200"], ["codePage", "12345"],
    ["clearVariant", "0"], ["clearVariant", "1"], ["clearVariant", "3"], ["clearVariant", "5"], ["clearVariant", "11"],
    ["clearVariant", "20"], ["clearVariant", "64"], ["clearVariant", "32767"], ["clearNull"],
    ["autoComplete", "zero", "2"],
    ["autoComplete", "e1", "2"], ["autoComplete", "e1", "4"], ["autoComplete", "e1", "6"],
    ["destroyWindow", "e1"],
    ["autoComplete", "e1", "2"],
];

var operations = new List<object>();
foreach (string[] step in script)
{
    string kind = step[0];
    StartupEntries.SetSavedError(789);
    int value = kind switch
    {
        "processorCount" => StartupEntries.ProcessorCount(),
        "background" => StartupEntries.Background(),
        "codePage" => StartupEntries.CodePage(int.Parse(step[1])),
        "clearVariant" => StartupEntries.ClearVariant(int.Parse(step[1])),
        "clearNull" => StartupEntries.ClearNullVariant(),
        "autoComplete" => StartupEntries.AutoComplete(windows[step[1]], int.Parse(step[2])),
        "destroyWindow" => Native.DestroyWindow(windows[step[1]]),
        _ => throw new InvalidOperationException(kind),
    };
    int error = kind == "codePage" ? StartupEntries.SavedError() : 0;
    operations.Add(new { kind, args = step[1..], expected = new { value, error } });
}
File.WriteAllText(output, JsonSerializer.Serialize(new
{
    clr = Environment.Version.ToString(), os = RuntimeInformation.OSDescription,
    architecture = RuntimeInformation.ProcessArchitecture.ToString(), ansiCodePage = Native.GetACP(), operations
}));
}

static class Native
{
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int width,
        int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32")] internal static extern int DestroyWindow(nint window);
    [DllImport("kernel32")] internal static extern int GetACP();
}
