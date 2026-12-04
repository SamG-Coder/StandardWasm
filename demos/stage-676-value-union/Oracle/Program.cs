using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ValueUnion;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] cases = [Probe.CreateBoolTrue, Probe.CreateBoolFalse, Probe.CreateByte, Probe.CreateInt, Probe.CreateObject, Probe.SkippedUnion, Probe.PackedColorRoundTrip, Probe.PackedThreeFields, Probe.PointThroughUnion,
    Probe.ByteParameter, Probe.BoolParameter];
string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
string core = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? typeof(object).Assembly.Location;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Memory.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), core },
    cases = cases.Select(run => new { name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run() })
}));
