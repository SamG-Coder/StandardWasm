// Call edges between the methods a Stage 117 census reaches (lane E of #329): for each reached method with an IL body, the
// reached methods its call, callvirt, newobj, ldftn and ldvirtftn instructions name. Cross-assembly MemberRefs resolve by
// type full name and method name, so overloads share edges (a superset). tools/blocking-sites uses the edges to find QCalls,
// which bind inside the runtime and are not in lane F's traces, called directly from executed-path methods.
// Usage, after node demos/stage-117-winforms-census/run.mjs (reads the census and the installed win-x86 packs):
//   dotnet run --project tools/CallEdges -- artifacts/winforms-census/census.json artifacts/winforms-census/edges.tsv
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json;

string censusPath = args[0], output = args[1];
var dirs = new[] { @"C:\Program Files (x86)\dotnet\shared\Microsoft.NETCore.App\10.0.10", @"C:\Program Files (x86)\dotnet\shared\Microsoft.WindowsDesktop.App\10.0.10", Path.Combine(Path.GetDirectoryName(censusPath)!, "publish") };
using var doc = JsonDocument.Parse(File.ReadAllBytes(censusPath));
var reached = new List<(string Asm, int Row, string Name, string? Native)>();
foreach (var m in doc.RootElement.GetProperty("methods").EnumerateArray())
{
    string? native = null;
    if (m.TryGetProperty("pinvoke", out var p) && p.ValueKind == JsonValueKind.Object)
        native = p.GetProperty("dll").GetString()!.ToLowerInvariant().Replace(".dll", "") + "!" + p.GetProperty("entry").GetString();
    reached.Add((m.GetProperty("assembly").GetString()!, m.GetProperty("methodDef").GetInt32(), m.GetProperty("name").GetString()!, native));
}
var readers = new Dictionary<string, (PEReader Pe, MetadataReader Md)>();
foreach (var asm in reached.Select(r => r.Asm).Distinct())
{
    string? path = dirs.Select(d => Path.Combine(d, asm + ".dll")).FirstOrDefault(File.Exists);
    if (path == null) { Console.Error.WriteLine("missing " + asm); continue; }
    var pe = new PEReader(File.OpenRead(path));
    readers[asm] = (pe, pe.GetMetadataReader());
}
string TypeName(MetadataReader md, EntityHandle h) => h.Kind switch
{
    HandleKind.TypeDefinition => Def(md, (TypeDefinitionHandle)h),
    HandleKind.TypeReference => Ref(md, (TypeReferenceHandle)h),
    _ => "?",
};
string Def(MetadataReader md, TypeDefinitionHandle h)
{
    var t = md.GetTypeDefinition(h);
    var outer = t.GetDeclaringType();
    return outer.IsNil ? md.GetString(t.Namespace) + "." + md.GetString(t.Name) : Def(md, outer) + "/" + md.GetString(t.Name);
}
string Ref(MetadataReader md, TypeReferenceHandle h)
{
    var t = md.GetTypeReference(h);
    return t.ResolutionScope.Kind == HandleKind.TypeReference ? Ref(md, (TypeReferenceHandle)t.ResolutionScope) + "/" + md.GetString(t.Name)
        : md.GetString(t.Namespace) + "." + md.GetString(t.Name);
}
// Index reached methods by (asm,row) and by "Type::Name".
var index = new Dictionary<(string, int), int>();
var byName = new Dictionary<string, List<int>>();
for (int i = 0; i < reached.Count; i++)
{
    index[(reached[i].Asm, reached[i].Row)] = i;
    if (!readers.TryGetValue(reached[i].Asm, out var r)) continue;
    var md = r.Md;
    var def = md.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(reached[i].Row));
    string key = Def(md, def.GetDeclaringType()) + "::" + md.GetString(def.Name);
    if (!byName.TryGetValue(key, out var list)) byName[key] = list = new();
    list.Add(i);
}
var callers = Enumerable.Range(0, reached.Count).Select(_ => new HashSet<int>()).ToArray();
for (int i = 0; i < reached.Count; i++)
{
    if (!readers.TryGetValue(reached[i].Asm, out var r)) continue;
    var md = r.Md;
    var def = md.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(reached[i].Row));
    if (def.RelativeVirtualAddress == 0) continue;
    var il = r.Pe.GetMethodBody(def.RelativeVirtualAddress).GetILReader();
    while (il.RemainingBytes > 0)
    {
        int op = il.ReadByte();
        if (op == 0xfe) op = 0xfe00 | il.ReadByte();
        int size = OperandSize(op, ref il);
        if (op is 0x28 or 0x6f or 0x73 or 0xfe06 or 0xfe07)
        {
            int token = il.ReadInt32();
            foreach (var target in Resolve(reached[i].Asm, md, token)) if (target != i) callers[target].Add(i);
        }
        else il.Offset += size;
    }
}
IEnumerable<int> Resolve(string asm, MetadataReader md, int token)
{
    var h = MetadataTokens.EntityHandle(token);
    if (h.Kind == HandleKind.MethodDefinition)
    {
        if (index.TryGetValue((asm, MetadataTokens.GetRowNumber(h)), out int t)) yield return t;
        yield break;
    }
    if (h.Kind == HandleKind.MethodSpecification) { foreach (var t in Resolve(asm, md, MetadataTokens.GetToken(md.GetMethodSpecification((MethodSpecificationHandle)h).Method))) yield return t; yield break; }
    if (h.Kind != HandleKind.MemberReference) yield break;
    var mr = md.GetMemberReference((MemberReferenceHandle)h);
    string parent = mr.Parent.Kind == HandleKind.TypeSpecification ? SpecName(md, (TypeSpecificationHandle)mr.Parent) : TypeName(md, mr.Parent);
    if (byName.TryGetValue(parent + "::" + md.GetString(mr.Name), out var list)) foreach (var t in list) yield return t;
}
string SpecName(MetadataReader md, TypeSpecificationHandle h)
{
    var blob = md.GetBlobReader(md.GetTypeSpecification(h).Signature);
    if (blob.ReadByte() != 0x15) return "?";
    blob.ReadByte();
    return TypeName(md, blob.ReadTypeHandle());
}
static int OperandSize(int op, ref BlobReader il)
{
    switch (op)
    {
        case 0x45: { int n = il.ReadInt32(); return n * 4; }
        case 0x20: case 0x22: case 0x28: case 0x29: case 0x6f: case 0x70: case 0x71: case 0x72: case 0x73: case 0x74: case 0x75: case 0x79: case 0x7b: case 0x7c: case 0x7d: case 0x7e: case 0x7f: case 0x80: case 0x81: case 0x8c: case 0x8d: case 0x8f: case 0xa3: case 0xa4: case 0xa5: case 0xc2: case 0xc6: case 0xd0: case 0xdd: case 0x38: case 0x39: case 0x3a: case 0x3b: case 0x3c: case 0x3d: case 0x3e: case 0x3f: case 0x40: case 0x41: case 0x42: case 0x43: case 0x44: case 0x27:
        case 0xfe06: case 0xfe07: case 0xfe15: case 0xfe16: case 0xfe1c: return 4;
        case 0x21: case 0x23: return 8;
        case 0x0e: case 0x0f: case 0x10: case 0x11: case 0x12: case 0x13: case 0x1f: case 0x2b: case 0x2c: case 0x2d: case 0x2e: case 0x2f: case 0x30: case 0x31: case 0x32: case 0x33: case 0x34: case 0x35: case 0x36: case 0x37: case 0xde: case 0xfe12: case 0xfe19: return 1;
        case 0xfe09: case 0xfe0a: case 0xfe0b: case 0xfe0c: case 0xfe0d: case 0xfe0e: return 2;
        default: return 0;
    }
}
// One line per edge: caller id, tab, callee id (census ids: Assembly#MethodDef).
using (var writer = new StreamWriter(output))
    for (int callee = 0; callee < reached.Count; callee++)
        foreach (int caller in callers[callee].OrderBy(c => c))
            writer.WriteLine(reached[caller].Asm + "#" + reached[caller].Row + "	" + reached[callee].Asm + "#" + reached[callee].Row);
Console.WriteLine("Wrote " + callers.Sum(c => c.Count) + " call edges between " + reached.Count + " reached methods to " + output + ".");
