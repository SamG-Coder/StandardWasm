using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using ReadOnlySpanPins;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
// The copy of a managed view, and stackalloc, live in the instance's linear memory.
Func<int>[] checks = [Probe.StringView, Probe.StringSlice, Probe.StackView, Probe.TwoBlocks,
    Probe.DefaultSpan, Probe.EmptyString];
var cases = checks.Select(run => (object)new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = true
}).ToList();
Func<int> negative = Probe.WritesThrough;
cases.Add(new
{
    name = negative.Method.Name, row = negative.Method.MetadataToken & 0xffffff, expected = negative(),
    rejection = new { status = -2, location = new[] { 0, negative.Method.MetadataToken & 0xffffff, PinStore(negative) } }
});

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), linkedCore },
    cases
}));

// The IL offset of the store into the pinned char& local, after the GetReference call.
static int PinStore(Func<int> method)
{
    byte[] il = method.Method.GetMethodBody()!.GetILAsByteArray()!;
    for (int at = 0; at + 5 < il.Length; at++)
        // call MemoryMarshal.GetReference<char> (a MethodSpec token, table 0x2b); stloc.N
        if (il[at] == 0x28 && il[at + 4] == 0x2b && il[at + 5] >= 0x0a && il[at + 5] <= 0x0d) return at + 5;
    throw new InvalidDataException("No pinned store after a call.");
}
