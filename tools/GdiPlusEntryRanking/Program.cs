// Ranks the gdiplus.dll entries the Stage 117 census reaches by their dependents (lane D2 of
// #329, decision 0135). Run:
//   dotnet run --project tools/GdiPlusEntryRanking -- <win-x86 Microsoft.WindowsDesktop.App dir> <census.json>
// census.json comes from `npm run demo -- stage-117-winforms-census` (artifacts/winforms-census).
// A dependent of an entry is a reached managed method that calls its P/Invoke declaration,
// directly or through other reached methods. The tool scans the IL of every reached method in
// the desktop pack for call, callvirt, newobj, ldftn and ldvirtftn. Callees are matched by
// "Namespace.Type::Method" name, so overloads merge, as they do in the census's method names.
// Output: one "<dependents>	<entry>" line per reached entry.
using System.Reflection.Metadata; using System.Reflection.Metadata.Ecma335; using System.Reflection.PortableExecutable; using System.Text.Json;
var dir = args[0]; var reached = new HashSet<string>(JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.GetProperty("methods").EnumerateArray().Select(m => m.GetProperty("name").GetString()!));
var callers = new Dictionary<string, HashSet<string>>(); var gdip = new Dictionary<string,string>();
foreach (var path in Directory.GetFiles(dir, "*.dll")) {
  PEReader pe; MetadataReader md; try { pe = new PEReader(File.OpenRead(path)); if(!pe.HasMetadata) continue; md = pe.GetMetadataReader(); } catch { continue; }
  string TypeName(EntityHandle h){ if(h.Kind==HandleKind.TypeDefinition){var t=md.GetTypeDefinition((TypeDefinitionHandle)h);var tn=md.GetString(t.Name);var ns=md.GetString(t.Namespace);var dt=t.GetDeclaringType(); if(!dt.IsNil){var o=md.GetTypeDefinition(dt);tn=md.GetString(o.Name)+"/"+tn;ns=md.GetString(o.Namespace);} return (ns.Length>0?ns+".":"")+tn;}
    if(h.Kind==HandleKind.TypeReference){var r=md.GetTypeReference((TypeReferenceHandle)h);var tn=md.GetString(r.Name);var ns=md.GetString(r.Namespace); if(r.ResolutionScope.Kind==HandleKind.TypeReference){var o=md.GetTypeReference((TypeReferenceHandle)r.ResolutionScope);tn=md.GetString(o.Name)+"/"+tn;ns=md.GetString(o.Namespace);} return (ns.Length>0?ns+".":"")+tn;}
    if(h.Kind==HandleKind.TypeSpecification){var s=md.GetTypeSpecification((TypeSpecificationHandle)h);var b=md.GetBlobReader(s.Signature);b.ReadByte(); if(b.ReadByte() is var k){} var th=b.ReadTypeHandle(); return TypeName(th);} return "?";}
  string DefName(MethodDefinitionHandle h){var d=md.GetMethodDefinition(h);return TypeName(d.GetDeclaringType())+"::"+md.GetString(d.Name);}
  string Target(int tok){var h=MetadataTokens.EntityHandle(tok); try{ if(h.Kind==HandleKind.MethodDefinition) return DefName((MethodDefinitionHandle)h);
    if(h.Kind==HandleKind.MemberReference){var m=md.GetMemberReference((MemberReferenceHandle)h); var p=m.Parent; return (p.Kind==HandleKind.MethodDefinition? TypeName(md.GetMethodDefinition((MethodDefinitionHandle)p).GetDeclaringType()) : TypeName(p))+"::"+md.GetString(m.Name);}
    if(h.Kind==HandleKind.MethodSpecification){var s=md.GetMethodSpecification((MethodSpecificationHandle)h); return Target(MetadataTokens.GetToken(s.Method));} }catch{} return "?";}
  foreach (var h in md.MethodDefinitions){var d=md.GetMethodDefinition(h); var imp=d.GetImport();
    if(!imp.Module.IsNil){var mod=md.GetString(md.GetModuleReference(imp.Module).Name); if(mod.Contains("gdiplus",StringComparison.OrdinalIgnoreCase)) gdip[DefName(h)]=md.GetString(imp.Name).Length>0?md.GetString(imp.Name):md.GetString(d.Name); continue;}
    if(d.RelativeVirtualAddress==0) continue; var caller=DefName(h); if(!reached.Contains(caller)) continue;
    try { var il=pe.GetMethodBody(d.RelativeVirtualAddress).GetILReader();
    while(il.RemainingBytes>0){ int op=il.ReadByte(); if(op==0xFE){op=0xFE00|il.ReadByte();}
      if(op==0x28||op==0x6F||op==0x73||op==0xFE06||op==0xFE07){int tok=il.ReadInt32(); var t=Target(tok); if(!callers.TryGetValue(t,out var s)) callers[t]=s=new(); s.Add(caller); continue;}
      il.Offset += Operand(op, ref il); } } catch (BadImageFormatException) { Console.Error.WriteLine("unreadable IL: " + caller); } }
}
foreach (var (decl, entry) in gdip.Where(g=>reached.Contains(g.Key)).OrderBy(g=>g.Value)) {
  var seen=new HashSet<string>(); var stack=new Stack<string>(); stack.Push(decl);
  while(stack.Count>0){var x=stack.Pop(); if(callers.TryGetValue(x,out var cs)) foreach(var c in cs) if(seen.Add(c)) stack.Push(c);}
  Console.WriteLine($"{seen.Count}	{entry}"); }
static int Operand(int op, ref BlobReader il){
  switch(op){
    case 0x0E: case 0x0F: case 0x10: case 0x11: case 0x12: case 0x13: case 0x1F: case 0xDE: return 1;
    case >=0x2B and <=0x37: return 1;
    case 0x20: case 0x22: case 0x29: return 4;
    case 0x21: case 0x23: return 8;
    case >=0x38 and <=0x44: case 0xDD: return 4;
    case 0x45: { int n=il.ReadInt32(); return 4*n; }
    case 0x27: case 0x70: case 0x71: case 0x72: case 0x74: case 0x75: case 0x79: case 0x7B: case 0x7C: case 0x7D: case 0x7E: case 0x7F: case 0x80: case 0x81: case 0x8C: case 0x8D: case 0x8F: case 0xA3: case 0xA4: case 0xA5: case 0xC2: case 0xC6: case 0xD0: return 4;
    case 0xFE06: case 0xFE07: case 0xFE09: case 0xFE0A: case 0xFE0B: case 0xFE0C: case 0xFE0D: case 0xFE0E: case 0xFE15: case 0xFE16: case 0xFE1C: return op is 0xFE09 or 0xFE0A or 0xFE0B or 0xFE0C or 0xFE0D or 0xFE0E ? 2 : 4;
    case 0xFE12: case 0xFE19: return 1;
    default: return 0; } }
