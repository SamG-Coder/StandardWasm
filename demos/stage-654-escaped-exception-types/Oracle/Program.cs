using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using EscapedExceptionTypes;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] cases = [Probe.ThrowsDerived, Probe.ThrowsBase, Probe.ThrowsWrapped, Probe.Returns];
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll"),
        typeof(object).Assembly.Location },
    cases = cases.Select(run =>
    {
        // The CLR's own answer: the escaped exception's full type name, or the return value.
        string type = null;
        int value = 0;
        try { value = run(); } catch (Exception e) { type = e.GetType().FullName; }
        return new { name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, type, value };
    })
}));
