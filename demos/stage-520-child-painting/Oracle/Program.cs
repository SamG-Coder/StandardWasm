using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 520 oracle: the fixture's own exports on the Windows x86 CLR against real user32 and comctl32
// v6. This stage shows windows, so before the fixture creates any, this thread moves to a private
// desktop made with CreateDesktop in the current window station (owner direction on #329: references
// are recorded on a hidden desktop only). The program never calls SwitchDesktop, so nothing appears
// on the input desktop, the taskbar or Alt+Tab, and no user input reaches the windows. Each
// operation of operations.json runs in order; its result, the message log at each "log" step and the
// captured pixels (as runs) at each "pixels" step are recorded for Edge to replay.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

nint desktop = Hidden.CreateDesktopW("StandardWasmStage520-" + Guid.NewGuid().ToString("N"), 0, 0, 0, 0x10000000, 0);
if (desktop == 0) throw new Win32Exception();
try
{
    // SetThreadDesktop succeeds only while the thread owns no windows or hooks.
    if (!Hidden.SetThreadDesktop(desktop)) throw new Win32Exception();
    Record(args);
}
finally
{
    Hidden.CloseDesktop(desktop);
}

static void Record(string[] args)
{
    using var input = JsonDocument.Parse(File.ReadAllText(args[0]));
    var operations = new List<object>();
    foreach (var operation in input.RootElement.GetProperty("operations").EnumerateArray())
    {
        string call = operation.GetProperty("call").GetString()!;
        var arguments = operation.GetProperty("args").EnumerateArray().Select(value => value.GetInt64()).ToArray();
        object expected;
        if (call == "log")
        {
            var entries = new List<int[]>();
            for (int i = 0; i < ChildPainting.LogCount(); i++)
                entries.Add(Enumerable.Range(0, 3).Select(field => ChildPainting.LogField(i, field)).ToArray());
            ChildPainting.ClearLog();
            expected = entries;
        }
        else if (call == "pixels")
        {
            expected = Enumerable.Range(0, ChildPainting.PixelCount()).Select(ChildPainting.PixelAt).ToArray();
        }
        else
        {
            MethodInfo method = typeof(ChildPainting).GetMethod(call, BindingFlags.Public | BindingFlags.Static)!;
            var values = arguments.Select(value => (object)(int)value).ToArray();
            expected = (int)method.Invoke(null, values)!;
        }
        operations.Add(new { call, args = arguments, expected });
    }

    File.WriteAllText(args[1], JsonSerializer.Serialize(new
    {
        clr = RuntimeInformation.FrameworkDescription + " " + RuntimeInformation.ProcessArchitecture,
        os = RuntimeInformation.OSDescription,
        operations
    }));
}

internal static class Hidden
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint attributes);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetThreadDesktop(nint desktop);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool CloseDesktop(nint desktop);
}
