using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using ThreadStaticFields;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.ThreadStaticColor, Probe.OrdinaryColor, Probe.ThreadStaticManagedMutate, Probe.InitializedManagedMutate,
    Probe.ThreadStaticStructCall, Probe.ThreadStaticStructMutate, Probe.OrdinaryStructCall, Probe.ThreadStaticScalarByref,
    Probe.ThreadStaticReference];
// Blittable addressed statics live in linear memory (the native aggregate path); the rest use Wasm globals and GC cells.
string[] linear = ["ThreadStaticStructCall", "ThreadStaticStructMutate", "OrdinaryStructCall"];
// Color's members reach String.Join's span conversion (CoreLib MethodDef 2602, IL 0x10), a strict stop past the ldsflda that
// this stage fixes; verify.mjs runs both Color cases in one trapping build instead.
string[] colors = ["ThreadStaticColor", "OrdinaryColor"];
Func<int> all = Probe.Colors;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), Path.Combine(runtime, "System.Drawing.Primitives.dll"),
        Path.Combine(runtime, "System.Threading.dll"), core },
    cases = checks.Select(run => new
    {
        name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(), memory = linear.Contains(run.Method.Name),
        rejection = colors.Contains(run.Method.Name) ? new { status = -2, location = new[] { 4, 2602, 16 } } : null,
    }),
    all = new { name = all.Method.Name, row = all.Method.MetadataToken & 0xffffff, expected = all() },
}));
