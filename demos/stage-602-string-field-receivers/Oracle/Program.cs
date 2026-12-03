using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using StringFieldReceivers;

// Stage 602: the x86 CLR's values, and for CharToString the location the compiler must name:
// CoreLib (bundle index 2) String.CreateFromChar(char)'s MethodDef row and the IL offset of its stfld.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
MethodInfo create = typeof(string).GetMethod("CreateFromChar", BindingFlags.NonPublic | BindingFlags.Static, [typeof(char)])
    ?? throw new InvalidOperationException("String.CreateFromChar(char) not found.");
byte[] il = create.GetMethodBody()!.GetILAsByteArray()!;
int store = Array.IndexOf(il, (byte)0x7d); // stfld
if (store < 0) throw new InvalidOperationException("Expected stfld in String.CreateFromChar.");
object Case(Func<int> probe, object? rejection = null) => rejection == null
    ? new { name = probe.Method.Name, row = probe.Method.MetadataToken & 0xffffff, expected = probe() }
    : new { name = probe.Method.Name, row = probe.Method.MetadataToken & 0xffffff, expected = probe(), rejection };
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases = new[]
    {
        Case(Probe.Concatenated),
        Case(Probe.CharToString, new { status = -2, location = new[] { 2, create.MetadataToken & 0xffffff, store } }),
    },
}));
