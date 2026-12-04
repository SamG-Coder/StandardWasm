using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using InstructionTraps;

// Stage 762 (decision 0221): the CLR's values for the trapping build's entries.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
int Row(string name) => typeof(Probe).GetMethod(name)!.MetadataToken & 0xffffff;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    assemblyName = typeof(Probe).Assembly.GetName().Name,
    changing = new { row = Row(nameof(Probe.Changing)), common = new[] { Probe.Changing(0), Probe.Changing(1) }, rare7 = Probe.Changing(7), rare8 = Probe.Changing(8) },
    whole = new { row = Row(nameof(Probe.CallsWhole)), common = Probe.CallsWhole(0), rare = Probe.CallsWhole(1) }
}));
