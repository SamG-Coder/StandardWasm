using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using VirtualCallsInPins;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
var cases = typeof(Probe).GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.MetadataToken).ToArray();
// AliasingOverride's pin cannot be proved: status -2 at its `fixed`, the pin sequence's ldloc at IL 0x29.
int aliasing = typeof(Probe).GetMethod("AliasingOverride")!.MetadataToken & 0xffffff;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll"),
        typeof(object).Assembly.Location },
    cases = cases.Select(run => new
    {
        name = run.Name, row = run.MetadataToken & 0xffffff, expected = (int)run.Invoke(null, null)!, memory = true,
        rejection = run.Name == "AliasingOverride" ? new { status = -2, location = new[] { 0, aliasing, 0x29 } } : null
    })
}));
