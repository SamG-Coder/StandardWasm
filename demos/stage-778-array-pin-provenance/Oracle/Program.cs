using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ArrayPinProvenance;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
var cases = typeof(Probe).GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.MetadataToken).ToArray();
int passed = typeof(Probe).GetMethod("PinnedArrayPassed")!.MetadataToken & 0xffffff;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll"),
        typeof(object).Assembly.Location,
        Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.InteropServices.dll") },
    cases = cases.Select(run => new
    {
        name = run.Name, row = run.MetadataToken & 0xffffff, expected = (int)run.Invoke(null, null)!, memory = true,
        // PinnedArrayPassed: status -2 at its pin, the pin sequence's ldloc at IL 0x1B.
        rejection = run.Name == "PinnedArrayPassed" ? new { status = -2, location = new[] { 0, passed, 0x1B } } : null
    })
}));
