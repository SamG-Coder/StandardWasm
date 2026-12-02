using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

// Stage 505 (#453, decisions 0162 and 0163). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values.
//
// String.GetHashCode uses the process-random Marvin.DefaultSeed, so its CLR values are not
// reproducible. For the StringHash* kernels the runner fixes the seed (stringSeed below), and the
// expected value is CoreLib's own System.Marvin.ComputeHash32 over the same text with that seed.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type kernels = Assembly.LoadFrom(fixture).GetType("RootObjectSlotsFixture.Kernels", throwOnError: true)!;

const ulong stringSeed = 0x0123456789ABCDEFUL;
var hashed = new Dictionary<string, string>
{
    ["StringHashEmpty"] = "", ["StringHashOne"] = "a", ["StringHashTwo"] = "ab", ["StringHashThree"] = "abc",
    ["StringHashLonger"] = "System.Windows.Forms", ["StringHashNonAscii"] = "été 中文",
    ["StringHashThroughRoot"] = "WinForms"
};
MethodInfo computeHash32 = typeof(object).Assembly.GetType("System.Marvin", throwOnError: true)!.GetMethod("ComputeHash32",
    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
    new[] { typeof(byte).MakeByRefType(), typeof(uint), typeof(uint), typeof(uint) }, null)
    ?? throw new InvalidOperationException("CoreLib has no Marvin.ComputeHash32(ref byte, uint, uint, uint).");
var marvin = computeHash32.CreateDelegate<MarvinHash>();
int Marvin(string text)
{
    byte[] bytes = Encoding.Unicode.GetBytes(text);
    byte first = 0;
    ref byte data = ref bytes.Length == 0 ? ref first : ref bytes[0];
    return marvin(ref data, (uint)bytes.Length, unchecked((uint)stringSeed), (uint)(stringSeed >> 32));
}

var cases = new List<object>();
int matched = 0;
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    // Reject* kernels run on the CLR too; the compiler must diagnose them (status -2) instead.
    bool rejected = method.Name.StartsWith("Reject", StringComparison.Ordinal);
    string expected = hashed.TryGetValue(method.Name, out string? text)
        ? Marvin(text).ToString() : method.Invoke(null, null)!.ToString()!;
    if (text != null) matched++;
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, rejected, expected });
}
if (matched != hashed.Count)
    throw new InvalidOperationException("Every StringHash text needs its kernel.");
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, stringSeed = stringSeed.ToString(), runtime = Environment.Version.ToString(),
    process = RuntimeInformation.ProcessArchitecture.ToString()
}));

delegate int MarvinHash(ref byte data, uint count, uint p0, uint p1);
