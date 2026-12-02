using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 490 (#426, decision 0143). The 32-bit CLR runs the fixture's call sequences: receivers
// made by one export and handed back to others, as a host does. Its runtime directory supplies
// the CoreLib and facades the Wasm runner bundles, and its results are the expected values.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Assembly assembly = Assembly.LoadFrom(fixture);
MethodInfo[] Exported(string type) => assembly.GetType("ExternalReceiverFixture." + type, throwOnError: true)!
    .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly).OrderBy(m => m.MetadataToken).ToArray();
MethodInfo[] exports = Exported("Exports");
MethodInfo Find(string name) => exports.Single(m => m.Name == name);

// A step calls an export with integers and references to earlier steps' results ("#n").
var cases = new List<object>();
void Case(string name, params (string Export, object[] Arguments)[] steps)
{
    var results = new List<object?>();
    foreach (var (export, arguments) in steps)
        results.Add(Find(export).Invoke(null, arguments.Select(a => a is string r ? results[int.Parse(r[1..])] : a).ToArray()));
    cases.Add(new
    {
        name,
        steps = steps.Select(s => new { export = s.Export, arguments = s.Arguments }),
        expected = results[^1]!.ToString()
    });
}

string[] kinds = { "rect", "square", "triangle", "circle", "null" };
for (int kind = 0; kind < kinds.Length; kind++)
{
    foreach (string consumer in new[] { "AreaOf", "SidesOf", "NameLength", "MeasureOf", "TwiceOf" })
        Case(consumer + " " + kinds[kind], ("Make", new object[] { kind, 3 }), (consumer, new object[] { "#0" }));
    foreach (string consumer in new[] { "HeldArea", "HeldMeasure", "HeldItems" })
        Case(consumer + " " + kinds[kind], ("Make", new object[] { kind, 3 }), ("Hold", new object[] { "#0" }), (consumer, new object[] { "#1" }));
}
Case("TriangleArea sealed", ("MakeTriangle", new object[] { 5, 6 }), ("TriangleArea", new object[] { "#0" }));
Case("AreaOf sealed through base", ("MakeTriangle", new object[] { 5, 6 }), ("AreaOf", new object[] { "#0" }));
Case("Total array", ("Line", new object[] { 4 }), ("Total", new object[] { "#0" }));
Case("Swap field", ("Make", new object[] { 0, 2 }), ("Hold", new object[] { "#0" }), ("Make", new object[] { 3, 2 }), ("Swap", new object[] { "#1", "#2" }));
Case("Swap field to null", ("Make", new object[] { 1, 2 }), ("Hold", new object[] { "#0" }), ("Make", new object[] { 4, 0 }), ("Swap", new object[] { "#1", "#2" }));

File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files,
    exports = exports.Select(m => new { name = m.Name, row = m.MetadataToken & 0xffffff }),
    rejected = Exported("Rejected").Select(m => new { name = m.Name, row = m.MetadataToken & 0xffffff }),
    cases,
    runtime = Environment.Version.ToString(),
    process = RuntimeInformation.ProcessArchitecture.ToString()
}));
