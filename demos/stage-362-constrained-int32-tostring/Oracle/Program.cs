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
// Int32.ToString override. Decision 0111 compiles its fresh-string pins, and decision 0112 lowers
// String.FastAllocateString directly (CoreCLR's wrapper went through TypeHandle.TypeHandleOf; Mono's
// is an internal call). Number.WriteTwoDigits' Unsafe.CopyBlockUnaligned into the caller's TChar*
// now lowers too (Stage 464), and the two profiles' closures stop in different places:
// - CoreCLR: Unsafe.As<TFrom, TTo>(ref TFrom), whose IL body is the JIT's placeholder (a located -2 at IL 0). Since
//   Stage 708 folds IsBitwiseEquatable<T> at a branch target, the bitwise search paths that reach it are kept for
//   primitive T (the CLR takes them too); before, the first stop was MemoryMarshal.AsBytes<T>'s span newobj;
// - Mono: Number's static constructor, at its first ldloca.s.
// Both are reported as unsupported at that instruction. Bundle index 2 is the linked CoreLib.
int[] formatting = Environment.GetEnvironmentVariable("STANDARDWASM_MONO_CORELIB") is null
    ? [GenericMethodRow(linkedCore, "System.Runtime.CompilerServices", "Unsafe", "As", 2), 0]
    : FirstOpcode(linkedCore, "System", "Number", ".cctor", 0x12, null);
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

// Returns [MethodDef row, IL offset] of the first one-byte opcode in the named method's IL body, found by
// decoding instruction lengths (so operand bytes never match). Only the opcodes these bodies use are sized.
// returns, when given, names the generic type the method returns (to pick one overload).
// The row of a CoreLib method definition with that name and generic arity.
static int GenericMethodRow(string path, string space, string type, string name, int arity)
{
    using var pe = new PEReader(File.OpenRead(path));
    MetadataReader md = pe.GetMetadataReader();
    foreach (MethodDefinitionHandle handle in md.MethodDefinitions)
    {
        MethodDefinition definition = md.GetMethodDefinition(handle);
        TypeDefinition owner = md.GetTypeDefinition(definition.GetDeclaringType());
        if (md.GetString(owner.Namespace) == space && md.GetString(owner.Name) == type &&
            md.GetString(definition.Name) == name && definition.GetGenericParameters().Count == arity)
            return MetadataTokens.GetRowNumber(handle);
    }
    throw new InvalidOperationException(type + "." + name);
}

static int[] FirstOpcode(string path, string space, string type, string name, byte opcode, string? returns)
{
    using var pe = new PEReader(File.OpenRead(path));
    MetadataReader md = pe.GetMetadataReader();
    foreach (MethodDefinitionHandle handle in md.MethodDefinitions)
    {
        MethodDefinition definition = md.GetMethodDefinition(handle);
        TypeDefinition owner = md.GetTypeDefinition(definition.GetDeclaringType());
        if (md.GetString(owner.Namespace) != space || md.GetString(owner.Name) != type ||
            md.GetString(definition.Name) != name || definition.RelativeVirtualAddress == 0) continue;
        if (returns != null)
        {
            // generic method signature: [0x10, arity, count, 0x15 GENERICINST, 0x11, TypeDefOrRef...]
            BlobReader blob = md.GetBlobReader(definition.Signature);
            blob.ReadByte(); blob.ReadCompressedInteger(); blob.ReadCompressedInteger();
            if (blob.ReadByte() != 0x15 || blob.ReadByte() != 0x11) continue;
            EntityHandle returned = blob.ReadTypeHandle();
            if (returned.Kind != HandleKind.TypeDefinition ||
                md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)returned).Name) != returns) continue;
        }
        byte[] il = pe.GetMethodBody(definition.RelativeVirtualAddress).GetILBytes()!;
        for (int at = 0; at < il.Length;)
        {
            byte op = il[at];
            if (op == opcode) return [MetadataTokens.GetRowNumber(handle), at];
            at += op == 0xfe ? 2 + (il[at + 1] == 0x1c || il[at + 1] == 0x15 ? 4 : il[at + 1] == 0x16 ? 4 : 0) :
                op == 0x1f || op == 0x12 || op == 0x13 || op == 0x11 || (op >= 0x2b && op <= 0x37) ? 2 :
                op == 0x20 || op == 0x28 || op == 0x6f || op == 0x73 || op == 0x72 || op == 0x80 || op == 0x7e ||
                op == 0x7b || op == 0x7d || op == 0x8d || op == 0xd0 || op == 0x8c || op == 0x71 || op == 0x81 ||
                (op >= 0x38 && op <= 0x44) ? 5 : 1;
        }
    }
    throw new InvalidDataException("The linked CoreLib has no " + type + "." + name + " with that opcode.");
}
