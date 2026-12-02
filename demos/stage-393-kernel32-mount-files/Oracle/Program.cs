using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 393 (issues #274 and #329, lane E, decision 0119). Run on the 32-bit CLR: the fixture's
// DllImports create, write, read and delete files through the real x86 kernel32. Each case runs
// with a fresh, empty temporary directory as the current directory, as the browser launch runs it
// in its mount's current directory. The runtime directory supplies the files the Wasm runner bundles.
if (Environment.Is64BitProcess || IntPtr.Size != 4)
    throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var files = new List<string> { fixture };
foreach (string name in new[] { "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib" })
    files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
Type cases = Assembly.LoadFrom(fixture).GetType("MountFilesFixture.Files", throwOnError: true)!;
string original = Environment.CurrentDirectory;
var results = new List<object>();
foreach (string name in new[] { "CreateAndWrite", "ReadBack", "Dispositions", "Truncation", "Sharing", "DeleteWhileOpen",
    "EndOfFileAndFlush", "AccessErrors", "PathErrors" })
{
    MethodInfo method = cases.GetMethod(name)!;
    string directory = Directory.CreateTempSubdirectory("stage393-").FullName;
    Environment.CurrentDirectory = directory;
    string expected = method.Invoke(null, null)!.ToString()!;
    Environment.CurrentDirectory = original;
    // Every case removes what it creates.
    if (Directory.EnumerateFileSystemEntries(directory).Any()) throw new InvalidOperationException(name + " left files behind");
    Directory.Delete(directory);
    results.Add(new { name, row = method.MetadataToken & 0xffffff, expected });
}
File.WriteAllText(Path.Combine(evidence, "oracle.json"), JsonSerializer.Serialize(new
{
    files, cases = results, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString(),
    os = RuntimeInformation.OSDescription
}));
