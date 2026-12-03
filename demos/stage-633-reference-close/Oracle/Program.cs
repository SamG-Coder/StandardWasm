using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 633 oracle: the fixture's own exports on the Windows x86 CLR against real user32 and comctl32
// v6. This stage shows windows, so before the fixture creates any, this thread moves to a private
// desktop made with CreateDesktop in the current window station (owner direction on #329: references
// are recorded on a hidden desktop only). The program never calls SwitchDesktop, so nothing appears
// on the input desktop, the taskbar or Alt+Tab, and no user input reaches the windows. Each
// operation of operations.json runs in order; its result, the message log at each "log" step and the
// captured pixels (as runs) at each "pixels" step are recorded for Edge to replay.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

nint desktop = Hidden.CreateDesktopW("StandardWasmStage633-" + Guid.NewGuid().ToString("N"), 0, 0, 0, 0x10000000, 0);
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
            for (int i = 0; i < ReferenceFrame.LogCount(); i++)
                entries.Add(Enumerable.Range(0, 3).Select(field => ReferenceFrame.LogField(i, field)).ToArray());
            ReferenceFrame.ClearLog();
            expected = entries;
        }
        else if (call == "pixels")
        {
            expected = Enumerable.Range(0, ReferenceFrame.PixelCount()).Select(ReferenceFrame.PixelAt).ToArray();
        }
        else
        {
            MethodInfo method = typeof(ReferenceFrame).GetMethod(call, BindingFlags.Public | BindingFlags.Static)!;
            var values = arguments.Select(value => (object)(int)value).ToArray();
            expected = (int)method.Invoke(null, values)!;
        }
        operations.Add(new { call, args = arguments, expected });
    }

    // The fixture stands for ReferenceForm only if its frames are the real app's: the "pixels" steps, in
    // order, must equal the recorded frames (first, typed, clicked) exactly, or nothing is recorded.
    using (var reference = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "recorded", "reference-close.win-x86.json"))))
    {
        var frames = reference.RootElement.GetProperty("frames").EnumerateArray().ToArray();
        var captured = operations.Select(operation => operation.GetType().GetProperty("expected")!.GetValue(operation)!).OfType<int[]>().ToArray();
        if (captured.Length != frames.Length) throw new InvalidOperationException("Expected " + frames.Length + " pixels steps, found " + captured.Length + ".");
        for (int i = 0; i < frames.Length; i++)
        {
            string step = frames[i].GetProperty("step").GetString()!;
            int[] recorded = frames[i].GetProperty("client").GetProperty("runs").EnumerateArray().Select(value => value.GetInt32()).ToArray();
            if (!recorded.SequenceEqual(captured[i]))
                throw new InvalidOperationException("The fixture's " + step + " frame differs from the real reference app's: " + Differences(recorded, captured[i]));
            Console.WriteLine("The fixture's " + step + " frame equals the real reference app's.");
        }
        // The close: the window-lifetime messages (the fixture's Lifetime set; focus messages' wParam as 0),
        // which windows remain, and the exit code must be the real app's.
        int[] lifetime = { 0x0010, 0x0090, 0x0046, 0x0047, 0x0281, 0x0282, 0x0002, 0x0082, 0x0006, 0x0086, 0x0007, 0x0008, 0x001c, 0x0018 };
        var expectedLog = reference.RootElement.GetProperty("close").EnumerateArray()
            .Select(entry => entry.EnumerateArray().Select(value => value.GetInt32()).ToArray())
            .Where(entry => lifetime.Contains(entry[1]))
            .Select(entry => new[] { entry[0], entry[1], entry[1] == 7 || entry[1] == 8 ? 0 : entry[2] }).ToList();
        int closeAt = operations.FindIndex(operation => (string)operation.GetType().GetProperty("call")!.GetValue(operation)! == "Close");
        var actualLog = (List<int[]>)operations[closeAt + 1].GetType().GetProperty("expected")!.GetValue(operations[closeAt + 1])!;
        if (actualLog.Count != expectedLog.Count || actualLog.Zip(expectedLog).Any(pair => !pair.First.SequenceEqual(pair.Second)))
            throw new InvalidOperationException("The fixture's close messages differ from the real app's: " +
                string.Join(" ", actualLog.Select(e => $"{e[0]}:{e[1]:x}")) + " vs " + string.Join(" ", expectedLog.Select(e => $"{e[0]}:{e[1]:x}")));
        int exitCode = reference.RootElement.GetProperty("exitCode").GetInt32();
        if ((int)operations[closeAt].GetType().GetProperty("expected")!.GetValue(operations[closeAt])! != exitCode)
            throw new InvalidOperationException("The fixture's exit code differs from the real app's.");
        int aliveMask = reference.RootElement.GetProperty("alive").EnumerateArray().Select((value, index) => value.GetBoolean() ? 1 << index : 0).Sum();
        if ((int)operations[closeAt + 2].GetType().GetProperty("expected")!.GetValue(operations[closeAt + 2])! != aliveMask)
            throw new InvalidOperationException("The windows left after the close differ from the real app's.");
        Console.WriteLine("The fixture's close (" + expectedLog.Count + " lifetime messages, exit code " + exitCode + ", no window left) equals the real reference app's.");
    }
    File.WriteAllText(args[1], JsonSerializer.Serialize(new
    {
        clr = RuntimeInformation.FrameworkDescription + " " + RuntimeInformation.ProcessArchitecture,
        os = RuntimeInformation.OSDescription,
        operations
    }));
}

// How many pixels differ, and the first few, for a failed check.
static string Differences(int[] expectedRuns, int[] actualRuns)
{
    static int[] Expand(int[] runs) { var list = new List<int>(); for (int i = 0; i < runs.Length; i += 2) for (int k = 0; k < runs[i + 1]; k++) list.Add(runs[i]); return list.ToArray(); }
    int[] expected = Expand(expectedRuns), actual = Expand(actualRuns);
    var first = new List<string>();
    int count = 0;
    for (int i = 0; i < Math.Min(expected.Length, actual.Length); i++)
        if (expected[i] != actual[i]) { count++; if (first.Count < 8) first.Add($"({i % 360},{i / 360}) {expected[i]:x8}/{actual[i]:x8}"); }
    return count + " pixels: " + string.Join(", ", first);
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
