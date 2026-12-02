using System.Reflection;

// A debugging aid for Stages 450-454 (decision 0135), outside the runner. On the x86 CLR it runs
// fixture kernels and prints every value each kernel mixed into its result (Plus.Trace). A
// browser mismatch can then be read value by value instead of by hash. Usage:
//   dotnet build -c Release demos/stage-450-gdiplus-graphics-state/Trace
//   "C:/Program Files (x86)/dotnet/dotnet.exe" demos/stage-450-gdiplus-graphics-state/Trace/bin/Release/net10.0/GdiPlusTrace.dll <fixture.dll> [kernel ...]
Assembly fixture = Assembly.LoadFrom(Path.GetFullPath(args[0]));
Type plus = fixture.GetType("GdiFixture.Plus", throwOnError: true)!;
Type kernels = fixture.GetType("GdiFixture.Kernels", throwOnError: true)!;
foreach (MethodInfo kernel in kernels.GetMethods(BindingFlags.Public | BindingFlags.Static)
    .Where(m => m.ReturnType == typeof(long) && m.GetParameters().Length == 0 && (args.Length < 2 || args.Skip(1).Contains(m.Name)))
    .OrderBy(m => m.MetadataToken))
{
    plus.GetField("Trace")!.SetValue(null, new long[4096]);
    plus.GetField("TraceCount")!.SetValue(null, 0);
    object? result = kernel.Invoke(null, null);
    var trace = (long[])plus.GetField("Trace")!.GetValue(null)!;
    int count = (int)plus.GetField("TraceCount")!.GetValue(null)!;
    Console.WriteLine(kernel.Name + " = " + result + " :: " + string.Join(" ", trace.Take(count)));
}
