using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using CharReferenceWalks;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.LibraryWalks, Probe.SliceWalks, Probe.BitmapSearches,
    Probe.AlternateSearchValues];
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // One strict build checks where whole-program compilation stops.
    strict = false,
}).ToList();
Func<int> all = Probe.All;

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"),
        Path.Combine(runtime, "System.Collections.dll"), Path.Combine(runtime, "System.Drawing.Primitives.dll"),
        Path.Combine(runtime, "System.ComponentModel.Primitives.dll"), linkedCore },
    cases,
    // The CoreLib searcher the CLR created for Probe.Alternate (BitmapCharSearchValues on x86).
    searcher = typeof(Probe).GetField("Alternate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
        .GetValue(null)!.GetType().Name,
    all = new { name = all.Method.Name, row = all.Method.MetadataToken & 0xffffff, expected = all() },
}));
