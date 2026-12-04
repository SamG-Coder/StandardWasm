using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using BitwiseEquatableTargets;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.ListOfItems, Probe.StringSearch, Probe.SearchChecks, Probe.ItemSearch, Probe.IntSearch];
// CoreLib is the bundle's sixth image (index 5). Before the fold every search stopped at IsBitwiseEquatable<T>
// [5, 33053, 0] or GetArrayDataReference<T> [5, 31670, 1]. Each now stops at the next located -2 past them.
var rejections = new Dictionary<string, (int Status, int[] Location)>
{
    // The string closure reaches CompareInfo.NlsCompareStringOrdinalIgnoreCase (a pinned char& local).
    ["StringSearch"] = (-2, [5, 13365, 1]),
    // IntSearch (the fold is true for int) runs since Stage 821: Unsafe.BitCast<int, int> no longer compiles CoreLib's
    // body, whose Unsafe.As<int, byte> placeholder was the stop [5, 33647, 0].
};
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    rejection = rejections.TryGetValue(run.Method.Name, out var stop) ? new { status = stop.Status, location = stop.Location } : null,
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), Path.Combine(runtime, "System.Collections.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
