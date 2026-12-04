using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using GenericComparerKeys;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
var cases = typeof(Probe).GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.MetadataToken).ToArray();
string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), typeof(object).Assembly.Location,
        Path.Combine(runtime, "System.Collections.dll") },
    cases = cases.Select(run => new { name = run.Name, row = run.MetadataToken & 0xffffff, expected = (int)run.Invoke(null, null)!, memory = false })
}));
