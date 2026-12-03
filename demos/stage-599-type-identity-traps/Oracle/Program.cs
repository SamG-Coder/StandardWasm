using System.Runtime.InteropServices;
using System.Text.Json;
using TypeIdentityTraps;

// Stage 599: the x86 CLR's values for the calendar entries and the assemblies the compiler reads.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
int Row(string name) => typeof(Probe).GetMethod(name)!.MetadataToken & 0xffffff;
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { "netstandard.dll", "System.Runtime.dll", "System.Globalization.Calendars.dll" }
        .Select(name => Path.Combine(runtime, name)).Append(core).ToArray(),
    entries = new object[]
    {
        new { name = nameof(Probe.MaxYear), row = Row(nameof(Probe.MaxYear)), expected = Probe.MaxYear() },
        new { name = nameof(Probe.MinYear), row = Row(nameof(Probe.MinYear)), expected = Probe.MinYear() },
    },
}));
