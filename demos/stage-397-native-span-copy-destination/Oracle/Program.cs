using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using NativeSpanCopy;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ConstantLength, Probe.LocalLength, Probe.TooShort, Probe.Empty, Probe.SubclassAllocated];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // stackalloc buffers live in the instance's linear memory.
    memory = run.Method.Name != nameof(Probe.SubclassAllocated)
}).Cast<object>().ToList();

// The ResourceManager constructor call with a user Assembly subclass is a located -2.
cases.Add(new
{
    name = nameof(Probe.SubclassResourceManager),
    row = ((Func<int>)Probe.SubclassResourceManager).Method.MetadataToken & 0xffffff,
    expected = Probe.SubclassResourceManager(),
    memory = true,
    rejection = new { status = -2, location = new[] { 0, ((Func<int>)Probe.SubclassResourceManager).Method.MetadataToken & 0xffffff,
        ResourceManagerCall() } }
});

// IL offset of `newobj ResourceManager(string, Assembly)`: the newobj of a MemberRef.
static int ResourceManagerCall()
{
    byte[] il = typeof(Probe).GetMethod(nameof(Probe.SubclassResourceManager))!.GetMethodBody()!.GetILAsByteArray()!;
    for (int at = 0; at + 5 <= il.Length; at++)
        if (il[at] == 0x73 && il[at + 4] == 0x0a) return at;
    throw new InvalidDataException("Expected newobj ResourceManager.");
}

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), linkedCore },
    cases
}));
