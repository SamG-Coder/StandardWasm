using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

// Shared by the stage oracles (owner concern on copied demo code, #329). An oracle project links this file with
//   <Compile Include="../../shared/OracleSupport.cs" />
// An oracle runs the stage's ordinary library on the 32-bit CLR: the CLR's results are the values the compiled
// Wasm must return, and its runtime directory supplies the CoreLib and facades the Wasm runner bundles.
internal static class OracleSupport
{
    // The x86 CLR is the reference: the compiler targets wasm32's 4-byte native width.
    public static void RequireX86()
    {
        if (Environment.Is64BitProcess || IntPtr.Size != 4)
            throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");
    }

    // The bundle the runner compiles: the fixture first, then the named assemblies of the running CLR.
    public static List<string> BundleFiles(string fixture, params string[] runtimeAssemblies)
    {
        string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var files = new List<string> { fixture };
        foreach (string name in runtimeAssemblies)
            files.Add(Path.Combine(runtimeDirectory, name + ".dll"));
        return files;
    }

    // One case per public static kernel of `typeName`, in metadata order: its name, its MethodDef row and the
    // CLR's result as text. Reject* kernels run on the CLR too; the compiler must diagnose them (status -2).
    public static List<object> KernelCases(string fixture, string typeName)
    {
        Type kernels = Assembly.LoadFrom(fixture).GetType(typeName, throwOnError: true)!;
        var cases = new List<object>();
        foreach (MethodInfo method in kernels.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .OrderBy(method => method.MetadataToken))
        {
            bool rejected = method.Name.StartsWith("Reject", StringComparison.Ordinal);
            cases.Add(new { name = method.Name, row = method.MetadataToken & 0xffffff, rejected,
                expected = method.Invoke(null, null)!.ToString() });
        }
        return cases;
    }

    // evidence/oracle.json: the bundle files, the cases, and the CLR version and process architecture, followed by
    // the properties of `extra` (an anonymous object a stage records besides, such as the OS description). The
    // serializer writes compact JSON, so joining the two objects gives the same bytes as one object with every
    // property in this order.
    public static void WriteOracle(string evidence, IEnumerable<string> files, List<object> cases, object? extra = null)
    {
        string json = JsonSerializer.Serialize(new
        {
            files, cases, runtime = Environment.Version.ToString(), process = RuntimeInformation.ProcessArchitecture.ToString()
        });
        if (extra != null)
        {
            string more = JsonSerializer.Serialize(extra);
            if (more != "{}") json = json.Substring(0, json.Length - 1) + "," + more.Substring(1);
        }
        File.WriteAllText(Path.Combine(evidence, "oracle.json"), json);
    }
}
