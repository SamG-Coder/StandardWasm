using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using IntrinsicPlaceholders;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
// Cases the module diagnoses instead of running (status -2 at [assembly, MethodDef, IL offset]; assembly 2 is the
// x86 CoreLib). The placeholder rows are the .NET 10.0.10 x86 CoreLib's.
var rejections = new Dictionary<string, int[]>
{
    // double/float.ConvertToIntegerNative<TInteger>: the self call on the primitive path (IntrinsicPlaceholders).
    ["DoubleConvertToIntegerNative"] = [2, 4713, 18],
    ["SingleConvertToIntegerNative"] = [2, 7664, 18],
    // Interlocked over byte and ushort: the caller's call is diagnosed before the intrinsic.
    ["InterlockedExchangeByte"] = [0, 21, 6],
    ["InterlockedExchangeUInt16"] = [0, 22, 6],
    ["InterlockedCompareExchangeByte"] = [0, 23, 6],
    ["InterlockedCompareExchangeUInt16"] = [0, 24, 6],
    // Unsafe's PlatformNotSupportedException placeholders (#616): AreSame, ByteOffset, AddByteOffset(nint), Unbox.
    ["UnsafeAreSame"] = [2, 33653, 0],
    ["UnsafeByteOffset"] = [2, 33678, 0],
    ["UnsafeByteOffsets"] = [2, 33673, 0],
    ["UnsafeUnbox"] = [2, 33688, 0],
    // Block and unaligned access over a managed byte location: diagnosed at the caller.
    ["UnsafeBlocks"] = [0, 38, 16],
    ["UnsafeUnaligned"] = [0, 39, 19],
};
var cases = typeof(Probe).GetMethods(BindingFlags.Public | BindingFlags.Static).OrderBy(m => m.MetadataToken).ToArray();
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    // Interlocked and Volatile forward through System.Threading.
    dependencies = new[] { Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll"),
        typeof(object).Assembly.Location,
        Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Threading.dll") },
    cases = cases.Select(run => new { name = run.Name, row = run.MetadataToken & 0xffffff, expected = (int)run.Invoke(null, null)!, memory = false,
        rejection = rejections.TryGetValue(run.Name, out var at) ? new { status = -2, location = at } : null })
}));
