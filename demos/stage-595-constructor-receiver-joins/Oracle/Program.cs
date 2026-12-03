using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ConstructorReceiverJoins;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
string core = typeof(object).Assembly.Location, runtime = Path.GetDirectoryName(core)!;
Func<int>[] checks = [Probe.StraightLine, Probe.AfterJoin];
// The located site: AfterBranch's constructor, at its call of set_Value after the join.
ConstructorInfo constructor = typeof(AfterBranch).GetConstructors().Single();
byte[] il = constructor.GetMethodBody()!.GetILAsByteArray()!;
int setter = typeof(AfterBranch).GetProperty(nameof(AfterBranch.Value))!.SetMethod!.MetadataToken;
int call = -1;
for (int at = 0; at + 5 <= il.Length && call < 0; at++)
    if (il[at] == 0x28 && BitConverter.ToInt32(il, at + 1) == setter) call = at;
if (call < 0) throw new InvalidOperationException("Expected call set_Value in AfterBranch's constructor.");
var cases = checks.Select(run => new
{
    name = run.Method.Name,
    row = run.Method.MetadataToken & 0xffffff,
    expected = run(),
    memory = false,
    rejection = run.Method.Name == nameof(Probe.AfterJoin)
        ? new { status = -2, location = new[] { 0, constructor.MetadataToken & 0xffffff, call } } : null
}).ToList();
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"), core },
    cases
}));
