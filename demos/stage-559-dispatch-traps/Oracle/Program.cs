using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DispatchTraps;

// Stage 559 (decision 0196): the CLR's values, and the call site the dispatch trap must name.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
MethodInfo site = typeof(Probe).GetMethod(nameof(Probe.ReceiverToString))!;
byte[] il = site.GetMethodBody()!.GetILAsByteArray()!;
int callvirt = Array.IndexOf(il, (byte)0x6f);
if (callvirt < 0) throw new InvalidOperationException("Expected callvirt Object.ToString.");
int toString = typeof(object).GetMethod(nameof(object.ToString))!.MetadataToken & 0xffffff;
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    assemblyName = typeof(Probe).Assembly.GetName().Name,
    site = new { row = site.MetadataToken & 0xffffff, offset = callvirt, toString },
    bird = Probe.ReceiverToString(0),
    eventArgs = Probe.ReceiverToString(1),
    legs = new { row = typeof(Probe).GetMethod(nameof(Probe.BirdLegs))!.MetadataToken & 0xffffff, expected = Probe.BirdLegs() }
}));
