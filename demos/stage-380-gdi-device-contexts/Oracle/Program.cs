using System.Reflection;
using System.Text.Json;

// GDI stages 380–382 (issue #330). Run on the 32-bit CLR: the fixture's DllImports bind to the
// real x86 gdi32 and user32, and each kernel's result is the expected value. A kernel that drew
// into Canvas leaves its top-down 32-bpp pixels in Canvas.Captured; they are saved as evidence
// next to the results so a mismatch can be diffed pixel by pixel.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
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
OracleSupport.WriteOracle(evidence, files, cases, new
{
    windows = Environment.OSVersion.Version.ToString()
});
