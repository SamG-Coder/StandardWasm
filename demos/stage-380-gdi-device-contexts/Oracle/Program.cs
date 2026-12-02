using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// GDI stages 380–382 (issue #330). Run on the 32-bit CLR: the fixture's DllImports bind to the
// real x86 gdi32 and user32, and each kernel's result is the expected value. A kernel that drew
// into Canvas leaves its top-down 32-bpp pixels in Canvas.Captured; they are saved as evidence
// next to the results so a mismatch can be diffed pixel by pixel.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Assembly assembly = Assembly.LoadFrom(fixture);
Type kernels = assembly.GetType("GdiFixture.Kernels", throwOnError: true)!;
Type canvas = assembly.GetType("GdiFixture.Canvas", throwOnError: true)!;
FieldInfo captured = canvas.GetField("Captured")!;
var cases = new List<object>();
foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Public | BindingFlags.Static)
    .Where(m => m.ReturnType == typeof(long) && m.GetParameters().Length == 0).OrderBy(m => m.MetadataToken))
{
    captured.SetValue(null, null);
    string expected = method.Invoke(null, null)!.ToString()!;
    var pixels = (int[]?)captured.GetValue(null);
    if (pixels != null)
        File.WriteAllText(Path.Combine(evidence, method.Name + ".pixels.json"), JsonSerializer.Serialize(new
        {
            width = (int)canvas.GetField("Width")!.GetValue(null)!, height = (int)canvas.GetField("Height")!.GetValue(null)!, pixels
        }));
    cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, expected });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    windows = Environment.OSVersion.Version.ToString()
}));
