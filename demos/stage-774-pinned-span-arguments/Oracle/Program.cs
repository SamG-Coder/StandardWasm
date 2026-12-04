using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using PinnedSpanArguments;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] cases = [Probe.StackallocName, Probe.SlicedName, Probe.ArrayName, Probe.EmptySpanPin];
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll"),
        typeof(object).Assembly.Location },
    cases = cases.Select(run => new { name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = run.Method.Name != "EmptySpanPin", trap = run.Method.Name == "ArrayName" })
}));
