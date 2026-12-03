using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using RuntimeTraps;

// Stage 555 (decision 0180): the CLR's values for the supported entries, and the location the
// compiler must name for Probe.Unsupported: its MethodDef row and the IL offset of mkrefany.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
MethodInfo unsupported = typeof(Probe).GetMethod(nameof(Probe.Unsupported))!;
byte[] il = unsupported.GetMethodBody()!.GetILAsByteArray()!;
int makeReference = Array.IndexOf(il, (byte)0xc6); // mkrefany
if (makeReference < 0) throw new InvalidOperationException("Expected mkrefany in Probe.Unsupported.");
int Row(string name) => typeof(Probe).GetMethod(name)!.MetadataToken & 0xffffff;
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"), core },
    supported = new object[]
    {
        new { name = nameof(Probe.Supported), row = Row(nameof(Probe.Supported)), inputs = new int[0], expected = Probe.Supported() },
        new { name = nameof(Probe.SupportedBeside), row = Row(nameof(Probe.SupportedBeside)), inputs = new[] { 0 }, expected = Probe.SupportedBeside(0) },
    },
    clrUnsupported = Probe.CallsUnsupported(4),
    sameLocation = new { row = Row(nameof(Probe.SameLocation)), clr = Probe.SameLocation() },
    trap = new
    {
        assemblyName = typeof(Probe).Assembly.GetName().Name,
        row = unsupported.MetadataToken & 0xffffff,
        offset = makeReference,
        callerRow = Row(nameof(Probe.CallsUnsupported)),
        kindRow = Row(nameof(Probe.TrapKind)),
    }
}));
