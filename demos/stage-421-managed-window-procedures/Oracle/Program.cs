using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 421 oracle: the fixture's own exports on the Windows x86 CLR against real user32. The
// fixture registers its managed window procedures and creates message-only windows (parent
// HWND_MESSAGE), which Windows never shows. Each operation of operations.json runs in order;
// its result, and the procedure log at each "log" step, are recorded for Edge to replay.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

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
        for (int i = 0; i < WindowProcedures.LogCount(); i++)
            entries.Add(Enumerable.Range(0, 5).Select(field => WindowProcedures.LogField(i, field)).ToArray());
        WindowProcedures.ClearLog();
        expected = entries;
    }
    else
    {
        MethodInfo method = typeof(WindowProcedures).GetMethod(call, BindingFlags.Public | BindingFlags.Static)!;
        var parameters = method.GetParameters();
        var values = new object[parameters.Length];
        for (int i = 0; i < values.Length; i++)
        {
            Type type = parameters[i].ParameterType;
            values[i] = type == typeof(int) ? (int)arguments[i] : type == typeof(uint) ? (uint)arguments[i] : (object)(nint)arguments[i];
        }
        object? result = method.Invoke(null, values);
        expected = result is nint word ? (int)word : (int)result!;
    }
    operations.Add(new { call, args = arguments, expected });
}

File.WriteAllText(args[1], JsonSerializer.Serialize(new
{
    clr = RuntimeInformation.FrameworkDescription + " " + RuntimeInformation.ProcessArchitecture,
    os = RuntimeInformation.OSDescription,
    operations
}));
