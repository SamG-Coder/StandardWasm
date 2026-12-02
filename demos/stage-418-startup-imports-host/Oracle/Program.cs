using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 418 (lane E of #329, decision 0150). Run on the 32-bit CLR (record with STANDARDWASM_RECORD_ORACLE=1):
// a fixed script through the fixture on an STA thread, with one hidden STATIC window that is never shown,
// recording each result and last error. GetStartupInfoW is read in a child of this oracle started by
// CreateProcessW with a zeroed STARTUPINFOW and CREATE_NO_WINDOW, as a plain launch, because the runner's
// own process is started with hidden, redirected standard handles.
if (Environment.Is64BitProcess) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
if (args.Length == 2 && args[0] == "--startup-child")
{
    File.WriteAllText(args[1], StartupImports.StartupInfo().ToString());
    return;
}
string output = args[0];
int childStartupInfo = Native.StartupInfoOfPlainChild();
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
        ["ctrlHandler", "4096", "1"], ["ctrlHandler", "4096", "1"], ["ctrlHandler", "4096", "0"], ["ctrlHandler", "4096", "0"],
        ["ctrlHandler", "4096", "0"], ["ctrlHandler", "0", "1"], ["ctrlHandler", "0", "0"],
        ["startupInfo"],
        ["createInstance", "1", "1"], ["createInstance", "1", "0"], ["createInstance", "0", "0"],
        ["regTypeLib", "1", "1"], ["regTypeLib", "1", "0"], ["regTypeLib", "0", "0"],
        ["stdAccessible", "zero", "1"], ["stdAccessible", "w1", "0"],
        ["lresultOfNull"],
        ["clientsListening"],
        ["raiseOnNull"],
    ];
    var operations = new List<object>();
    foreach (string[] step in script)
    {
        string kind = step[0];
        StartupImports.SetSavedError(789);
        int value = kind switch
        {
            "ctrlHandler" => StartupImports.ConsoleCtrlHandler(int.Parse(step[1]), int.Parse(step[2])),
            "startupInfo" => childStartupInfo,
            "createInstance" => StartupImports.CreateInstance(int.Parse(step[1]), int.Parse(step[2])),
            "regTypeLib" => StartupImports.RegTypeLib(int.Parse(step[1]), int.Parse(step[2])),
            "stdAccessible" => StartupImports.StdAccessible(windows[step[1]], int.Parse(step[2])),
            "lresultOfNull" => StartupImports.LresultOfNull(),
            "clientsListening" => StartupImports.ClientsListening(),
            "raiseOnNull" => StartupImports.RaiseOnNull(),
            _ => throw new InvalidOperationException(kind),
        };
        int error = kind == "ctrlHandler" ? StartupImports.SavedError() : 0;
        operations.Add(new { kind, args = step[1..], expected = new { value, error } });
    }
    Native.DestroyWindow(window);
    File.WriteAllText(output, JsonSerializer.Serialize(new
    {
        clr = Environment.Version.ToString(), os = RuntimeInformation.OSDescription,
        architecture = RuntimeInformation.ProcessArchitecture.ToString(), operations
    }));
}

static unsafe class Native
{
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int width,
        int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32")] internal static extern int DestroyWindow(nint window);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int CreateProcessW(string? application, char* commandLine, nint processAttributes, nint threadAttributes,
        int inheritHandles, int flags, nint environment, string? directory, byte* startupInfo, nint* processInformation);
    [DllImport("kernel32")] private static extern int WaitForSingleObject(nint handle, int milliseconds);
    [DllImport("kernel32")] private static extern int GetExitCodeProcess(nint process, int* code);
    [DllImport("kernel32")] private static extern int CloseHandle(nint handle);

    internal static int StartupInfoOfPlainChild()
    {
        string file = Path.Combine(Path.GetTempPath(), "stage418-startup-" + Environment.ProcessId + ".txt");
        string line = "\"" + Environment.ProcessPath + "\" \"" + Path.Combine(AppContext.BaseDirectory, "Oracle.dll") +
            "\" --startup-child \"" + file + "\"";
        char[] command = (line + "\0").ToCharArray();
        byte* startup = stackalloc byte[68];
        for (int i = 0; i < 68; i++) startup[i] = 0;
        *(int*)startup = 68;
        nint* information = stackalloc nint[4];
        fixed (char* text = command)
            if (CreateProcessW(null, text, 0, 0, 0, 0x08000000, 0, null, startup, information) == 0)
                throw new InvalidOperationException("CreateProcessW failed: " + Marshal.GetLastWin32Error());
        if (WaitForSingleObject(information[0], 60000) != 0) throw new InvalidOperationException("The startup child timed out.");
        int code;
        GetExitCodeProcess(information[0], &code);
        CloseHandle(information[0]);
        CloseHandle(information[1]);
        if (code != 0) throw new InvalidOperationException("The startup child exited with " + code);
        int value = int.Parse(File.ReadAllText(file));
        File.Delete(file);
        return value;
    }
}
