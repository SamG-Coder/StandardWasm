using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

// Rows and IL read from a specific image rather than from the loaded assembly. A Cecil rewrite
// re-emits every table and may renumber MethodDefs, so a row taken by reflection from the original
// assembly can name a different method in the rewritten one. These fixtures link the compiler
// source, so the shift moves whenever src/ gains or loses methods: a rejection case then compiled
// an unrelated method and reported success (#329, PrimitiveGenericCases after #451).
internal static class ImageRows
{
    // The MethodDef row of the uniquely named method `name` on top-level `type` in `image`.
    internal static int Find(byte[] image, Type type, string name)
    {
        using var pe = new PEReader(new MemoryStream(image));
        var metadata = pe.GetMetadataReader();
        return Find(metadata, type, name);
    }

    // The IL body of that method in `image`.
    internal static byte[] Body(byte[] image, Type type, string name)
    {
        using var pe = new PEReader(new MemoryStream(image));
        var metadata = pe.GetMetadataReader();
        var method = metadata.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(Find(metadata, type, name)));
        return pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
    }

    private static int Find(MetadataReader metadata, Type type, string name)
    {
        int found = 0;
        foreach (var handle in metadata.TypeDefinitions)
        {
            var definition = metadata.GetTypeDefinition(handle);
            if (!definition.GetDeclaringType().IsNil || metadata.GetString(definition.Name) != type.Name ||
                metadata.GetString(definition.Namespace) != (type.Namespace ?? ""))
                continue;
            foreach (var method in definition.GetMethods())
            {
                if (metadata.GetString(metadata.GetMethodDefinition(method).Name) != name) continue;
                if (found != 0) throw new InvalidOperationException($"{type.Name}.{name} is overloaded.");
                found = MetadataTokens.GetRowNumber(method);
            }
        }
        return found != 0 ? found : throw new InvalidOperationException($"Missing {type.Name}.{name} in the image.");
    }
}
