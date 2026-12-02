using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using ConstrainedInt32ToString;

if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Each helper must contain the exact shape under test. Returns the IL offset of
// constrained. (FE 16 <token>) when it is followed by callvirt.
static int ConstrainedOffset(string name)
{
    byte[] il = typeof(Probe).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!
        .GetMethodBody()!.GetILAsByteArray()!;
    int prefix = Array.IndexOf(il, (byte)0xfe);
    if (prefix < 0 || prefix + 6 >= il.Length || il[prefix + 1] != 0x16 || il[prefix + 6] != 0x6f)
        throw new InvalidDataException(name + ": expected constrained. followed by callvirt.");
    return prefix;
}

static int Row(string name) =>
    typeof(Probe).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.MetadataToken & 0xffffff;

foreach (string name in new[] { "Format", "Same", "Hash", "Inherited" }) ConstrainedOffset(name);
byte[] boxed = typeof(Probe).GetMethod("FormatBoxed", BindingFlags.Static | BindingFlags.NonPublic)!
    .GetMethodBody()!.GetILAsByteArray()!;
if (Array.IndexOf(boxed, (byte)0x8c) < 0 || Array.IndexOf(boxed, (byte)0x6f) < 0)
    throw new InvalidDataException("FormatBoxed: expected box followed by callvirt.");

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core)!;
string linkedCore = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") ?? core;
Func<int>[] checks = [Probe.EqualsStillDirect, Probe.AuthoredValue, Probe.Int32Hash];
var cases = checks.Select(run => (object)new
{
    name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run()
}).ToList();

// The constrained and boxed Int32 ToString calls now link to the original
// Int32.ToString override. Decision 0111 compiles its fresh-string pins (for example
// Number.NegativeInt32ToDecStr writing digits into a FastAllocateString result), so the
// formatting closure now stops in TypeHandle.TypeHandleOf<T>: typeof(T).TypeHandle is a
// runtime type handle descriptor, passed where the CoreLib RuntimeTypeHandle struct is
// expected. Decision 0110 reports that conversion as unsupported at the instruction after
// the get_TypeHandle call. Mono's CoreLib has no TypeHandleOf; its stop is the body-less
// internal-call String.FastAllocateString(int), which the compiler does not bind (method-level).
// Bundle index 2 is the linked CoreLib.
int[] formatting = AfterTypeHandleRead(linkedCore) ?? InternalAllocator(linkedCore);
foreach (Func<int> run in new Func<int>[] { Probe.Zero, Probe.Positive, Probe.Minimum, Probe.Maximum,
    Probe.BoxedPositive, Probe.BoxedMinimum, Probe.UpdatedLocal })
    cases.Add(new
    {
        name = run.Method.Name, row = run.Method.MetadataToken & 0xffffff, expected = run(),
        rejection = new { status = -2, location = new[] { 2, formatting[0], formatting[1] } }
    });

// A value type that inherits Object.ToString needs a boxed receiver. It keeps
// its diagnostic at the constrained prefix.
cases.Add(new
{
    name = nameof(Probe.InheritedValue), row = ((Func<int>)Probe.InheritedValue).Method.MetadataToken & 0xffffff,
    expected = Probe.InheritedValue(),
    rejection = new { status = -2, location = new[] { 0, Row("Inherited"), ConstrainedOffset("Inherited") } }
});

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "System.Runtime.dll"), linkedCore },
    cases
}));

// Returns [MethodDef row, IL offset] of the instruction after the callvirt Type.get_TypeHandle
// in System.Runtime.CompilerServices.TypeHandle.TypeHandleOf of the CoreLib image used for linking.
static int[]? AfterTypeHandleRead(string path)
{
    using var pe = new PEReader(File.OpenRead(path));
    MetadataReader md = pe.GetMetadataReader();
    foreach (MethodDefinitionHandle handle in md.MethodDefinitions)
    {
        MethodDefinition definition = md.GetMethodDefinition(handle);
        TypeDefinition owner = md.GetTypeDefinition(definition.GetDeclaringType());
        if (md.GetString(owner.Namespace) != "System.Runtime.CompilerServices" || md.GetString(owner.Name) != "TypeHandle" ||
            md.GetString(definition.Name) != "TypeHandleOf") continue;
        byte[] il = pe.GetMethodBody(definition.RelativeVirtualAddress).GetILBytes()!;
        for (int at = 0; at + 5 <= il.Length; at++)
        {
            if (il[at] != 0x6f) continue; // callvirt
            var target = MetadataTokens.EntityHandle(BitConverter.ToInt32(il, at + 1));
            if (target.Kind == HandleKind.MethodDefinition &&
                md.GetString(md.GetMethodDefinition((MethodDefinitionHandle)target).Name) == "get_TypeHandle")
                return [MetadataTokens.GetRowNumber(handle), at + 5];
        }
    }
    return null;
}

// Returns [MethodDef row, -1] of a body-less String.FastAllocateString (Mono's internal call).
static int[] InternalAllocator(string path)
{
    using var pe = new PEReader(File.OpenRead(path));
    MetadataReader md = pe.GetMetadataReader();
    foreach (MethodDefinitionHandle handle in md.MethodDefinitions)
    {
        MethodDefinition definition = md.GetMethodDefinition(handle);
        TypeDefinition owner = md.GetTypeDefinition(definition.GetDeclaringType());
        if (md.GetString(owner.Namespace) == "System" && md.GetString(owner.Name) == "String" &&
            md.GetString(definition.Name) == "FastAllocateString" && definition.RelativeVirtualAddress == 0)
            return [MetadataTokens.GetRowNumber(handle), -1];
    }
    throw new InvalidDataException("The linked CoreLib has neither TypeHandle.TypeHandleOf nor an internal FastAllocateString.");
}
