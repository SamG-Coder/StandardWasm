using System.Reflection;
using System.Runtime.InteropServices;

// Stage 390 (issues #274 and #329, lane E). Run on the 32-bit CLR: the fixture's DllImports bind
// to the real x86 kernel32 and ole32, and their results are the expected values. Each OLE case
// runs on a fresh thread in the apartment the browser launch is configured with, because the
// CLR initializes COM for a thread from its apartment state before running it.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
var files = OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Runtime.InteropServices", "System.Private.CoreLib");
Type services = Assembly.LoadFrom(fixture).GetType("ProcessServicesFixture.Services", throwOnError: true)!;

string Run(string name, ApartmentState apartment)
{
    string? value = null;
    var thread = new Thread(() => value = services.GetMethod(name)!.Invoke(null, null)!.ToString());
    thread.SetApartmentState(apartment);
    thread.Start();
    thread.Join();
    return value!;
}

var cases = new List<object>();
foreach (string name in new[] { "PseudoHandles", "Identities", "Clocks", "SystemTimeFields", "ThreadErrorMode",
    "CriticalSections", "ConditionVariableTimeout", "AutoResetEvent", "ManualResetEvent", "TimedWait", "MultipleObjects",
    "ClosedHandle", "WrongHandles", "OleSingleThreaded", "OleReserved", "OleMultithreaded", "WrapperDeclarations", "RuntimeIdentity" })
{
    MethodInfo method = services.GetMethod(name)!;
    string apartment = name == "OleMultithreaded" ? "mta" : "sta";
    // The launch's thread is the CLR's main thread, so its managed identity is read there.
    string expected = name == "RuntimeIdentity" ? method.Invoke(null, null)!.ToString()! :
        Run(name, apartment == "mta" ? ApartmentState.MTA : ApartmentState.STA);
    cases.Add(new { name, apartment, row = method.MetadataToken & 0xffffff, expected });
}
OracleSupport.WriteOracle(evidence, files, cases, new
{
    os = RuntimeInformation.OSDescription
});
