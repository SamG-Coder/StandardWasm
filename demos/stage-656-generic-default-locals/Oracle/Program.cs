using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using GenericDefaults;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.DefaultInt, Probe.DefaultString, Probe.DefaultStruct, Probe.DefaultNullable,
    Probe.DefaultByte, Probe.BoxByte, Probe.DefaultBool, Probe.BoxBool, Probe.DefaultChar, Probe.BoxChar,
    Probe.DefaultShort, Probe.BoxShort, Probe.DefaultLong, Probe.BoxLong, Probe.DefaultDouble,
    Probe.BoxDouble, Probe.DefaultNativeInt, Probe.BoxNativeInt, Probe.DefaultEnum, Probe.BoxEnum,
    Probe.DefaultObject, Probe.BoxObject, Probe.DefaultInterface, Probe.BoxInterface, Probe.DefaultArray,
    Probe.BoxArray, Probe.DefaultClass, Probe.BoxClass, Probe.DefaultKeyValue, Probe.BoxKeyValue,
    Probe.DefaultRange, Probe.BoxRange, Probe.NullTests, Probe.HolderValues];
// `box !!0` of the default value stays a located -2 when T is an array (BoxArray), a box site rather than a default(T)
// site. NullTests's CanBeNull<int?> compiles since Stage 702 (a Nullable<T> box that only meets a null test).
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    ["BoxArray"] = (-2, [0, 2, 9]),
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    memory = false,
    rejection = rejections.TryGetValue(run.Method.Name, out var stop) ? new { status = stop.Status, location = stop.Location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
