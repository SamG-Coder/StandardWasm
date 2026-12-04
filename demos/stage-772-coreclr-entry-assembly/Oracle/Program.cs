using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Dependency = EntryAssemblyDependency.Probe;

internal static class Program
{
    private static void Main(string[] args)
    {
        if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
        string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location);
        // CoreCLR's own CoreLib: Assembly.GetEntryAssembly reaches GetEntryAssemblyInternal, whose body uses
        // the GetEntryAssemblyNative QCall (ObjectHandleOnStack). Stage 238 covers Mono's leaf.
        string core = typeof(object).Assembly.Location;
        Func<int>[] cases = [ProgramProbe.DefaultEntry, ProgramProbe.OverrideAndRestore, ProgramProbe.ExplicitNull];
        File.WriteAllText(args[0], JsonSerializer.Serialize(new
        {
            runtime = Environment.Version.ToString(),
            assembly = typeof(ProgramProbe).Assembly.Location,
            dependencies = new[] { typeof(Dependency).Assembly.Location, Path.Combine(runtime, "System.Runtime.dll"),
                Path.Combine(runtime, "netstandard.dll"), core },
            cases = cases.Select(run => new { name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run() })
        }));
    }
}
