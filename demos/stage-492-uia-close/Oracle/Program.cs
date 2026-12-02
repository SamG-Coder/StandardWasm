using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 492 (lane E of #329, decision 0156). Run on the 32-bit CLR (record with STANDARDWASM_RECORD_ORACLE=1): a fixed
// script through the fixture on an STA thread with one hidden STATIC window that is never shown, recording each result.
if (Environment.Is64BitProcess) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string output = args[0];
var sta = new Thread(Record);
sta.SetApartmentState(ApartmentState.STA);
sta.Start();
sta.Join();

void Record()
{
    nint window = Native.CreateWindowExW(0, "STATIC", "w1", 0, 0, 0, 10, 10, 0, 0, 0, 0);
    if (window == 0) throw new InvalidOperationException("Could not create the hidden window.");
    var windows = new Dictionary<string, nint> { ["w1"] = window, ["zero"] = 0 };
    string[][] script =
    [
        ["returnProvider", "w1", "0"], ["returnProvider", "w1", "-25"], ["returnProvider", "zero", "0"],
        ["disconnectNull"],
        ["hostProvider", "zero", "1"], ["hostProvider", "w1", "0"],
    ];
    var operations = new List<object>();
    foreach (string[] step in script)
    {
        string kind = step[0];
        int value = kind switch
        {
            "returnProvider" => UiaClose.ReturnProvider(windows[step[1]], int.Parse(step[2])),
            "disconnectNull" => UiaClose.DisconnectNull(),
            "hostProvider" => UiaClose.HostProvider(windows[step[1]], int.Parse(step[2])),
            _ => throw new InvalidOperationException(kind),
        };
        operations.Add(new { kind, args = step[1..], expected = new { value, error = 0 } });
    }
    Native.DestroyWindow(window);
    File.WriteAllText(output, JsonSerializer.Serialize(new
    {
        clr = Environment.Version.ToString(), os = RuntimeInformation.OSDescription,
        architecture = RuntimeInformation.ProcessArchitecture.ToString(), operations
    }));
}

static class Native
{
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int width,
        int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32")] internal static extern int DestroyWindow(nint window);
}
