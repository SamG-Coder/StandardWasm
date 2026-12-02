using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 419 (lane E of #329, decision 0152). Run on the 32-bit CLR (record with STANDARDWASM_RECORD_ORACLE=1).
// The script runs in a child of this oracle started by CreateProcessW with a zeroed STARTUPINFOW, no window,
// and exactly the launch's environment block: SystemRoot=C:\Windows, windir=C:\Windows, SystemDrive=C:. The
// parent's own environment (the runner's) would otherwise leak into the results.
if (Environment.Is64BitProcess) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
if (args.Length == 2 && args[0] == "--child")
{
    string[][] script =
    [
        ["variable", "0", "64"], ["variable", "1", "64"], ["variable", "2", "64"], ["variable", "3", "64"],
        ["variable", "4", "64"], ["variable", "0", "10"], ["variable", "0", "11"], ["variable", "0", "0"],
        ["expand", "0", "128"], ["expand", "1", "128"], ["expand", "2", "128"], ["expand", "3", "128"], ["expand", "4", "128"],
        ["expand", "0", "5"], ["expand", "0", "0"],
        ["systemDirectory", "64"], ["systemDirectory", "5"], ["systemDirectory", "0"],
        ["free", "0"], ["free", "4660"],
    ];
    var operations = new List<object>();
    foreach (string[] step in script)
    {
        string kind = step[0];
        ProcessEnvironment.SetSavedError(789);
        int value = kind switch
        {
            "variable" => ProcessEnvironment.Variable(int.Parse(step[1]), int.Parse(step[2])),
            "expand" => ProcessEnvironment.Expand(int.Parse(step[1]), int.Parse(step[2])),
            "systemDirectory" => ProcessEnvironment.SystemDirectory(int.Parse(step[1])),
            "free" => ProcessEnvironment.Free(int.Parse(step[1])),
            _ => throw new InvalidOperationException(kind),
        };
        operations.Add(new { kind, args = step[1..], expected = new { value, error = ProcessEnvironment.SavedError() } });
    }
    File.WriteAllText(args[1], JsonSerializer.Serialize(operations));
    return;
}
string output = args[0];
string child = Path.Combine(Path.GetTempPath(), "stage419-" + Environment.ProcessId + ".json");
Native.RunChild(child);
var recorded = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(child));
File.Delete(child);
File.WriteAllText(output, JsonSerializer.Serialize(new
{
    clr = Environment.Version.ToString(), os = RuntimeInformation.OSDescription,
    architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    environment = Native.LaunchEnvironment, operations = recorded
}));

static unsafe class Native
{
    internal static readonly string[] LaunchEnvironment = ["SystemDrive=C:", "SystemRoot=C:\\Windows", "windir=C:\\Windows"];

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int CreateProcessW(string? application, char* commandLine, nint processAttributes, nint threadAttributes,
        int inheritHandles, int flags, char* environment, string? directory, byte* startupInfo, nint* processInformation);
    [DllImport("kernel32")] private static extern int WaitForSingleObject(nint handle, int milliseconds);
    [DllImport("kernel32")] private static extern int GetExitCodeProcess(nint process, int* code);
    [DllImport("kernel32")] private static extern int CloseHandle(nint handle);

    internal static void RunChild(string file)
    {
        string line = "\"" + Environment.ProcessPath + "\" \"" + Path.Combine(AppContext.BaseDirectory, "Oracle.dll") +
            "\" --child \"" + file + "\"";
        char[] command = (line + "\0").ToCharArray();
        // A sorted, double-NUL-terminated Unicode environment block.
        char[] block = (string.Join("\0", LaunchEnvironment) + "\0\0").ToCharArray();
        byte* startup = stackalloc byte[68];
        for (int i = 0; i < 68; i++) startup[i] = 0;
        *(int*)startup = 68;
        nint* information = stackalloc nint[4];
        const int createNoWindow = 0x08000000, createUnicodeEnvironment = 0x400;
        fixed (char* text = command)
        fixed (char* environment = block)
            if (CreateProcessW(null, text, 0, 0, 0, createNoWindow | createUnicodeEnvironment, environment, null, startup, information) == 0)
                throw new InvalidOperationException("CreateProcessW failed: " + Marshal.GetLastWin32Error());
        if (WaitForSingleObject(information[0], 60000) != 0) throw new InvalidOperationException("The child timed out.");
        int code;
        GetExitCodeProcess(information[0], &code);
        CloseHandle(information[0]);
        CloseHandle(information[1]);
        if (code != 0) throw new InvalidOperationException("The child exited with " + code);
    }
}
