using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DispatchTrapReceivers;

// Stage 796: the CLR's values, and the call site, declared method and failing receiver the trap message must name.
if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
MethodInfo site = typeof(Probe).GetMethod(nameof(Probe.CloneLegs))!;
byte[] il = site.GetMethodBody()!.GetILAsByteArray()!;
int callvirt = Array.IndexOf(il, (byte)0x6f); // the first callvirt is Animal.Clone
if (callvirt < 0) throw new InvalidOperationException("Expected callvirt Animal.Clone.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), core },
    assemblyName = typeof(Probe).Assembly.GetName().Name,
    site = new { row = site.MetadataToken & 0xffffff, offset = callvirt },
    clone = typeof(Animal).GetMethod(nameof(Animal.Clone))!.MetadataToken & 0xffffff,
    bird = typeof(Bird).MetadataToken & 0xffffff,
    animal = Probe.CloneLegs(0),
    birdLegs = Probe.CloneLegs(1)
}));
