using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Utf8EncoderPins;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.CountChars, Probe.CountString, Probe.BytesFromChars, Probe.BytesFromString, Probe.BytesFromSpan,
    Probe.BytesArray];
Func<int> all = Probe.All;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"), core },
    cases = checks.Select(run => new
    {
        name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
        // One strict build checks where whole-program compilation stops.
        strict = run.Method.Name == "BytesFromString",
    }),
    all = new { name = all.Method.Name, row = all.Method.MetadataToken & 0xffffff, expected = all() },
}));
