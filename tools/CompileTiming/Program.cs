using System.Diagnostics;
using BootstrapLibrary;

// Times the bootstrap compiler (Stage 13's BootstrapLibrary) natively on the .NET JIT: one trapping
// bundle build (decision 0180), as scripts/bench-compile.mjs runs the same build in headless Edge.
// Usage: CompileTiming <bundle.bin> <entries.bin> <runs>. The first run includes JIT compilation; the
// best run is the steady state. Prints one JSON line.
// CompileTiming <bundle.bin> <entries.bin> --parallel <n>: n compiles at once in this process (as the Stage 117
// census runs them); every module must equal a sequential compile's, which checks the compiler's shared caches.
if (args.Length == 4 && args[2] == "--parallel")
{
    byte[] parallelBundle = File.ReadAllBytes(args[0]), parallelEntries = File.ReadAllBytes(args[1]);
    byte[] Build()
    {
        byte[] output = new byte[1 << 24];
        int built = CompilerExports.CompileBundleTrapping(parallelBundle, parallelEntries, output, CompilerExports.CreateDiagnostic(),
            CompilerExports.CreateTrapWarnings(8192), new byte[1 << 23]);
        return output.AsSpan(0, Math.Max(0, built)).ToArray();
    }
    byte[] reference = Build();
    var results = new byte[int.Parse(args[3])][];
    var parallelWatch = Stopwatch.StartNew();
    Parallel.For(0, results.Length, i => results[i] = Build());
    bool same = results.All(result => result.AsSpan().SequenceEqual(reference));
    Console.WriteLine("{\"parallel\":" + results.Length + ",\"length\":" + reference.Length + ",\"identical\":" + (same ? "true" : "false") +
        ",\"ms\":" + Math.Round(parallelWatch.Elapsed.TotalMilliseconds) + "}");
    return same && reference.Length > 0 ? 0 : 1;
}
if (args.Length != 3) { Console.Error.WriteLine("Usage: CompileTiming <bundle.bin> <entries.bin> <runs>"); return 2; }
byte[] bundle = File.ReadAllBytes(args[0]), entries = File.ReadAllBytes(args[1]);
int runs = int.Parse(args[2]);
var times = new List<double>();
int length = 0, traps = 0;
for (int i = 0; i < runs; i++)
{
    byte[] output = new byte[1 << 24];
    int[] location = CompilerExports.CreateDiagnostic();
    int[] warnings = CompilerExports.CreateTrapWarnings(8192);
    byte[] messages = new byte[1 << 23];
    var watch = Stopwatch.StartNew();
    length = CompilerExports.CompileBundleTrapping(bundle, entries, output, location, warnings, messages);
    times.Add(watch.Elapsed.TotalMilliseconds);
    traps = warnings[0];
    if (i == 0) File.WriteAllBytes(Path.ChangeExtension(args[0], ".native.wasm"), output.AsSpan(0, Math.Max(0, length)).ToArray());
}
if (Environment.GetEnvironmentVariable("PROBE") == "1") { var t = typeof(CompilerExports).Assembly.GetType("PortableCompiler.MethodCompiler"); foreach (var n in new[]{"ProbeCalls","ProbeAny","ProbeScanned","ProbeTicks","ProbeUnresolvedLength"}) Console.WriteLine(n + " " + t.GetField(n, System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).GetValue(null)); Console.WriteLine("tickfreq " + Stopwatch.Frequency); }
Console.WriteLine("{\"length\":" + length + ",\"traps\":" + traps + ",\"firstMs\":" + Math.Round(times[0]) +
    ",\"bestMs\":" + Math.Round(times.Min()) + ",\"runs\":[" + string.Join(",", times.Select(t => Math.Round(t))) + "]}");
return length > 0 ? 0 : 1;
