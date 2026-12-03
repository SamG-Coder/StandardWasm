using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ImmutableBytePins;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected the x86 CLR.");
Func<int>[] methods = [Probe.First, Probe.LastAndTerminator, Probe.SeparateConsumer];
string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { "System.Runtime.dll", "System.Memory.dll", "System.Private.CoreLib.dll" }
        .Select(name => Path.Combine(runtime, name)),
    cases = methods.Select(run =>
    {
        // SeparateConsumer, which passes the pinned pointer to another method, now compiles too and
        // reads the pinned bytes through module memory like the others.
        int row = run.Method.MetadataToken & 0xffffff;
        return new { name = run.Method.Name, row, memory = true, expected = run() };
    })
}));
