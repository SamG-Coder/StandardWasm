using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using StringTryGetSpan;

// Stage 600: the x86 CLR's value for each probe, and the probe's MethodDef row.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] probes =
[
    Probe.OrdinalFound, Probe.OrdinalOutsideWindow, Probe.OrdinalEmptyWindow, Probe.OrdinalPastEnd,
    Probe.OrdinalNegativeCount, Probe.OrdinalWrappingRange, Probe.CompareInfoIndexOf, Probe.CompareInfoIndexOfPastEnd,
    Probe.CompareInfoCompare, Probe.CompareInfoCompareLess, Probe.CompareInfoComparePastEnd,
];
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    cases = probes.Select(probe => new { name = probe.Method.Name, row = probe.Method.MetadataToken & 0xffffff, expected = probe() }).ToList(),
}));
