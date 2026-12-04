using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 682 (#329, #232, decision 0217). Run on the 32-bit CLR: its runtime directory supplies the CoreLib and facades
// the Wasm runner bundles, and its results are the expected values. Reject* kernels run on the CLR too, but
// the compiler must diagnose them: -2 located at the kernel's own call named in `rejections`.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Collections", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Assembly assembly = Assembly.LoadFrom(fixture);
Type kernels = assembly.GetType("SystemArrayValuesFixture.Kernels", throwOnError: true)!;
var rejections = new Dictionary<string, string>
{
    ["RejectPrimitiveSource"] = "Copy",
    ["RejectWithRankTwoArray"] = "get_Length"
};

var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
    .OrderBy(method => method.MetadataToken))
{
    int row = method.MetadataToken & 0xffffff;
    string expected = method.Invoke(null, null)!.ToString()!;
    int[]? location = rejections.TryGetValue(method.Name, out string? callee) ? new[] { 0, row, CallOffset(method, callee) } : null;
    cases.Add(new { name = method.Name, row, expected, location });
}
if (cases.Count(test => test.GetType().GetProperty("location")!.GetValue(test) != null) != rejections.Count)
    throw new InvalidOperationException("Every rejection needs its kernel.");
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString()
}));

// The IL offset of the only call or callvirt in `method` whose target is named `callee`.
static int CallOffset(MethodInfo method, string callee)
{
    byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
    int found = -1;
    for (int at = 0; at + 4 < il.Length; at++)
    {
        if (il[at] != 0x28 && il[at] != 0x6f) continue;
        int token = BitConverter.ToInt32(il, at + 1);
        MethodBase? target;
        try { target = method.Module.ResolveMethod(token); } catch (ArgumentException) { continue; }
        if (target?.Name != callee) continue;
        if (found >= 0) throw new InvalidOperationException(method.Name + " calls " + callee + " twice.");
        found = at;
    }
    return found >= 0 ? found : throw new InvalidOperationException(method.Name + " has no call to " + callee + ".");
}
