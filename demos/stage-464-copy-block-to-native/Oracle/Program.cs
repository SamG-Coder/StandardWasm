using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using CopyBlocks;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
// The copies write the instance's linear memory (stackalloc buffers).
Func<int>[] checks = [Probe.StaticToNative, Probe.StaticOffset, Probe.NativeToNative, Probe.ZeroLength];
var cases = checks.Select(run => (object)new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = true
}).ToList();
Func<int> negative = Probe.ManagedDestination;
cases.Add(new
{
    name = negative.Method.Name, row = negative.Method.MetadataToken & 0xffffff, expected = negative(),
    rejection = new { status = -2, location = new[] { 0, negative.Method.MetadataToken & 0xffffff, CopyCall(negative) } }
});

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), linkedCore },
    cases
}));

// The IL offset of the last call in the method: Unsafe.CopyBlockUnaligned.
static int CopyCall(Func<int> method)
{
    byte[] il = method.Method.GetMethodBody()!.GetILAsByteArray()!;
    int last = -1;
    for (int at = 0; at + 5 <= il.Length; at++)
        if (il[at] == 0x28 && il[at + 4] == 0x0a) last = at; // call <MemberRef>
    return last;
}
