using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 640 oracle. Run on the 32-bit CLR with the Windows Desktop runtime: System.Drawing's
// Image.FromStream and new Bitmap(Stream) call the real x86 gdiplus.dll through WinForms' managed
// IStream. Each kernel's result is the expected value; its decoded ARGB pixels are saved as evidence.
// files lists the bundle the browser compiles: the fixture, then (in name order, as this runtime binds
// them) its references and the direct references of the Windows Desktop assemblies among them, which
// hold System.Drawing's code. The full transitive closure (69 assemblies, 47 MB) would reach Xml, Http
// and Json, which nothing on these paths calls.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
Assembly assembly = Assembly.LoadFrom(fixture);
Type kernels = assembly.GetType("FromStreamFixture.Kernels", throwOnError: true)!;
FieldInfo captured = kernels.GetField("Captured")!;
var cases = new List<object>();
var captures = new List<(string name, int width, int height, int[] pixels)>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Public | BindingFlags.Static)
    .Where(m => m.ReturnType == typeof(long) && m.GetParameters().Length == 0).OrderBy(m => m.MetadataToken))
{
    captured.SetValue(null, null);
    string expected = method.Invoke(null, null)!.ToString()!;
    var pixels = (int[]?)captured.GetValue(null);
    if (pixels != null)
        captures.Add((method.Name, (int)kernels.GetField("CapturedWidth")!.GetValue(null)!,
            (int)kernels.GetField("CapturedHeight")!.GetValue(null)!, pixels));
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, expected });
}
var closure = new SortedDictionary<string, string>(StringComparer.Ordinal);
string desktop = Path.GetDirectoryName(typeof(System.Drawing.Bitmap).Assembly.Location)!;
var pending = new Queue<Assembly>(new[] { assembly });
while (pending.Count != 0)
    foreach (AssemblyName reference in pending.Dequeue().GetReferencedAssemblies())
    {
        if (closure.ContainsKey(reference.Name!)) continue;
        Assembly bound = Assembly.Load(reference);
        closure.Add(reference.Name!, bound.Location);
        if (Path.GetDirectoryName(bound.Location)!.Equals(desktop, StringComparison.OrdinalIgnoreCase)) pending.Enqueue(bound);
    }
foreach (string name in new[] { "System.Private.CoreLib", "netstandard" })
    closure.TryAdd(name, Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, name + ".dll"));
var files = new List<string> { fixture };
files.AddRange(closure.Values);
foreach (var (name, width, height, pixels) in captures)
    File.WriteAllText(Path.Combine(evidence, name + ".pixels.json"), JsonSerializer.Serialize(new { width, height, pixels }));
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    windows = Environment.OSVersion.Version.ToString()
}));
