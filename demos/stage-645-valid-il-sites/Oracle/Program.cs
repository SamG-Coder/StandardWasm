using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ValidIlSites;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] cases = [Probe.InterfaceIdentity, Probe.UnionFieldThroughRef, Probe.UnionStoreDiagnostic];
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { typeof(object).Assembly.Location },
    cases = cases.Select(run =>
    {
        int row = run.Method.MetadataToken & 0xffffff;
        // A store into the explicit union through get_data's ref is valid IL that is not lowered:
        // -2 at the stfld (IL 0x1A), never the malformed-IL status -1.
        int? unsupported = run.Method.Name == nameof(Probe.UnionStoreDiagnostic) ? 0x1a : null;
        return new
        {
            name = run.Method.Name, row, expected = run(), memory = false,
            rejection = unsupported.HasValue ? new { status = -2, location = new[] { 0, row, unsupported.Value } } : null
        };
    })
}));
