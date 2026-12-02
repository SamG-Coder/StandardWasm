using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using CovariantArrayViews;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Unsupported covariant views must be a located -2 at the conversion `stloc` (IL 6).
static int ViewOffset(string name)
{
    byte[] il = typeof(Probe).GetMethod(name)!.GetMethodBody()!.GetILAsByteArray()!;
    bool store = il[6] >= 0x0a && il[6] <= 0x0d || il[6] == 0x13; // stloc.0-3 or stloc.s
    if (il[0] != 0x17 || il[1] != 0x8d || !store)
        throw new InvalidDataException(name + ": expected ldc.i4.1; newarr; stloc, found " + BitConverter.ToString(il, 0, 8) + ".");
    return 6;
}

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
var rejected = new HashSet<string> { nameof(Probe.TypeArrayMismatch), nameof(Probe.ClassArrayMatch), nameof(Probe.StringArrayMismatch) };
Func<int>[] checks = [Probe.TypeArrayMismatch, Probe.ClassArrayMatch, Probe.StringArrayMismatch,
    Probe.TypeArrayOwnView, Probe.ClassArrayOwnView];
var cases = checks.Select(run =>
{
    int row = run.Method.MetadataToken & 0xffffff;
    object? rejection = rejected.Contains(run.Method.Name)
        ? new { status = -2, location = new[] { 0, row, ViewOffset(run.Method.Name) } } : null;
    return new { name = run.Method.Name, row, expected = run(), rejection };
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), linkedCore },
    cases
}));
