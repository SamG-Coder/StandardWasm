using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace StandardWasm;

// Stage 462: the CoreCLR x86 CoreLib's own TextInfo.ToLowerAsciiInvariant, whose
// fixed (char* pSource = s) is a read-only pin of a string it did not create (#273).
public static class Program
{
    private const int Count = 9;

    public static void Main(string[] args)
    {
        if (IntPtr.Size != 4) throw new InvalidOperationException("Use the Windows x86 CLR.");
        string corePath = typeof(object).Assembly.Location;
        using var core = new PEReader(File.OpenRead(corePath));
        MetadataReader metadata = core.GetMetadataReader();
        File.WriteAllText(args[0], JsonSerializer.Serialize(new
        {
            runtime = Environment.Version + "/" + RuntimeInformation.ProcessArchitecture,
            core = corePath,
            assembly = typeof(AsciiCaseProbe).Assembly.Location,
            rows = new
            {
                lower = MethodRow(metadata, "System.Globalization", "TextInfo", "ToLowerAsciiInvariant", [0, 1, 0x0e, 0x0e]),
                // Negative: PathInternal.EqualStartingCharacterCount pins both strings and then advances
                // copies of the pointers, which the read-only proof does not accept, so it stays -2.
                escaping = MethodRow(metadata, "System.IO", "PathInternal", "EqualStartingCharacterCount", [0, 3, 0x08, 0x0e, 0x0e, 0x02]),
                input = Row(nameof(AsciiCaseProbe.Input)),
                codeUnit = Row(nameof(AsciiCaseProbe.CodeUnit))
            },
            report = Report()
        }));
    }

    private static int MethodRow(MetadataReader metadata, string space, string type, string name, byte[] signature)
    {
        var owner = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).Single(definition =>
            metadata.GetString(definition.Namespace) == space && metadata.GetString(definition.Name) == type);
        return MetadataTokens.GetRowNumber(owner.GetMethods().Single(handle =>
        {
            var method = metadata.GetMethodDefinition(handle);
            return metadata.GetString(method.Name) == name && metadata.GetBlobBytes(method.Signature).SequenceEqual(signature);
        }));
    }

    private static int Row(string name) => typeof(AsciiCaseProbe).GetMethod(name)!.MetadataToken & 0xffffff;

    private static string Report()
    {
        var lower = typeof(System.Globalization.TextInfo).GetMethod("ToLowerAsciiInvariant",
            BindingFlags.NonPublic | BindingFlags.Static, binder: null, types: [typeof(string)], modifiers: null)!;
        var report = new StringBuilder();
        for (int index = 0; index < Count; index++)
        {
            string input = AsciiCaseProbe.Input(index);
            report.Append("ASCII|").Append(index).Append('|');
            try
            {
                var changed = (string)lower.Invoke(null, [input])!;
                report.Append(ReferenceEquals(input, changed) ? "same" : "fresh");
                foreach (char unit in changed) report.Append('|').Append((int)unit);
            }
            catch (TargetInvocationException error)
            {
                report.Append(error.InnerException!.GetType().Name);
            }
            report.Append('\n');
        }
        return report.ToString();
    }
}
