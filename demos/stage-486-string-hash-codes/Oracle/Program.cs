using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 486 (#329 lane A). Run on the 32-bit CLR: its runtime directory supplies the CoreLib and
// facades the Wasm runner bundles. String.GetHashCode seeds Marvin from BCryptGenRandom; the Wasm
// host answers it with the bytes below, so the expected Hash* values are CoreLib's own
// Marvin.ComputeHash32 over each string's UTF-16 bytes with that seed.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
byte[] seedBytes = Enumerable.Range(0, 8).Select(k => (byte)((k * 37 + 11) & 255)).ToArray();
ulong seed = BitConverter.ToUInt64(seedBytes, 0);
var marvin = typeof(object).Assembly.GetType("System.Marvin", throwOnError: true)!
    .GetMethod("ComputeHash32", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
        new[] { typeof(byte).MakeByRefType(), typeof(uint), typeof(uint), typeof(uint) })!;
var hash = marvin.CreateDelegate<Hash>();
var inputs = new Dictionary<string, string>
{
    ["HashEmpty"] = "", ["HashOdd"] = "abcde", ["HashEven"] = "abcd",
    ["HashLong"] = "The quick brown fox jumps over the lazy dog.",
    ["HashNonAscii"] = "été 中文 😀",
};
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "System.Runtime", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type kernels = Assembly.LoadFrom(fixture).GetType("StringHashCodes.Kernels", throwOnError: true)!;
var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    string expected;
    if (inputs.TryGetValue(method.Name, out string? text))
    {
        byte[] bytes = MemoryMarshal.AsBytes(text.AsSpan()).ToArray();
        byte first = bytes.Length == 0 ? (byte)0 : bytes[0];
        expected = bytes.Length == 0
            ? hash(ref first, 0, (uint)seed, (uint)(seed >> 32)).ToString()
            : hash(ref bytes[0], (uint)bytes.Length, (uint)seed, (uint)(seed >> 32)).ToString();
    }
    else expected = method.Invoke(null, null)!.ToString()!;
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, rejected = false, expected });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, seed = seedBytes.Select(b => (int)b).ToArray(), runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString()
}));

delegate int Hash(ref byte data, uint count, uint p0, uint p1);
