using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using BufferBlockCopy;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] cases = [Probe.Copies, Probe.Overlaps, Probe.Failures, Probe.IntArrayDiagnostic];

// The IL offset of the call to Buffer.BlockCopy (0x28 call, then the MemberRef token).
int BlockCopyCall(MethodInfo method)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    for (int at = 0; at + 5 <= il.Length; at++)
        if (il[at] == 0x28 && method.Module.ResolveMethod(BitConverter.ToInt32(il, at + 1)) is { Name: "BlockCopy" }) return at;
    throw new InvalidOperationException("No BlockCopy call in " + method.Name);
}

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll"),
        typeof(object).Assembly.Location },
    cases = cases.Select(run =>
    {
        int row = run.Method.MetadataToken & 0xffffff;
        // An int[] has 4-byte elements, so BlockCopy's byte offsets are not element indices: -2.
        bool rejected = run.Method.Name == nameof(Probe.IntArrayDiagnostic);
        return new
        {
            name = run.Method.Name, row, expected = run(), memory = false,
            rejection = rejected ? new { status = -2, location = new[] { 0, row, BlockCopyCall(run.Method) } } : null
        };
    })
}));
