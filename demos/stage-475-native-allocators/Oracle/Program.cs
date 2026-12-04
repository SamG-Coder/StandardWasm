using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using NativeAllocators;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.MallocZero, Probe.MallocWriteRead, Probe.CallocZeroed, Probe.FreeNull, Probe.AlignedMalloc,
    Probe.CoTaskMem, Probe.LocalMemory, Probe.BstrLayout, Probe.MarshalHGlobal, Probe.MarshalCoTaskMem, Probe.MarshalBstr,
    Probe.SharedHeap, Probe.MoveableFlags];
// Marshal.StringToBSTR gets past its allocation but its closure reaches string comparison. The first located -2
// in that closure is Ordinal.EqualsIgnoreCase_Scalar (CoreLib MethodDef 14333; past it since Stage 668, the stop is CompareInfo.NlsCompareStringOrdinalIgnoreCase, MethodDef 13365, IL 0x01;, IL 0x0E), Unsafe.AddByteOffset on a
// char reference. It moves deeper as the WinForms-compiles milestone clears stops (#603).
string[] rejected = ["MarshalBstr"];
// Decision 0138: a constant LMEM_MOVEABLE request is a located -2 at the LocalAlloc call.
var il = typeof(Probe).GetMethod("MoveableFlags")!.GetMethodBody()!.GetILAsByteArray()!;
int moveableCall = Array.IndexOf(il, (byte)0x28);
var cases = checks.Select(run => new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
    // The heap lives in the instance's linear memory (decisions 0104 and 0138).
    memory = true,
    rejection = run.Method.Name == "MoveableFlags" ? new { status = -2, location = new[] { 0, run.Method.MetadataToken & 0xffffff, moveableCall } } :
        rejected.Contains(run.Method.Name) ? new { status = -2, location = new[] { 3, 13365, 1 } } : null
}).ToList();

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Runtime.InteropServices.dll"), linkedCore },
    cases
}));
