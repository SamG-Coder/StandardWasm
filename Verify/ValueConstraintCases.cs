using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.Loader;
using BootstrapLibrary;
using ValueConstraintDemo;
using ValueConstraintDependency;
using Cecil = Mono.Cecil;

internal static class ValueConstraintCases
{
    internal static void Add(List<object> cases)
    {
        const int capacity = 65536;
        byte[] consumer = File.ReadAllBytes(typeof(Kernels).Assembly.Location);
        byte[] dependency = File.ReadAllBytes(typeof(Frame).Assembly.Location);
        byte[] bundle = BundleCases.Pack(consumer, dependency);
        byte[] output = new byte[capacity];
        int[] location = CompilerExports.CreateDiagnostic();

        string run = nameof(Kernels.Run);
        byte[] entries = Manifest(run);
        int length = CompilerExports.CompileBundleDetailed(bundle, entries, output, location);
        if (length < 1) throw new InvalidOperationException($"{run} returned {length} at [{string.Join(", ", location)}].");
        string hex = Convert.ToHexString(output.AsSpan(0, length)).ToLowerInvariant();
        foreach (int value in new[] { int.MinValue, -7, 0, 7, int.MaxValue })
            cases.Add(new
            {
                module = "BootstrapLibrary", method = "CompileBundle", fixture = "nonnullable constraint ordinary arguments",
                inputs = new[] { Encode(bundle), Encode(entries) },
                generated = new { capacity, bundle = true, arguments = new[] { value }, hex },
                expected = Kernels.Run(value)
            });

        string constrained = nameof(Kernels.ReadConstraint);
        byte[] badReference = EncodeReference(consumer, constrained);
        AssertClrReferenceFailure(badReference, dependency, constrained);
        Reject(badReference, constrained, "reference argument");

        if (Kernels.RejectStandaloneConstructor(null) != 1 || Kernels.RejectNominal(null) != 1)
            throw new InvalidOperationException("CLR did not accept the valid constraint declarations.");

        // Decision 0137 proves a class constraint through the linked base chain, so the CLR's
        // accepted NominalDerived : NominalBase argument now compiles and runs (it was -2 before).
        Accept(nameof(Kernels.RejectNominal), "nominal class constraint", Kernels.RejectNominal(null));
        // Stage 543 proves `new()` on a generic class instantiation (Int32 satisfies it), so
        // ConstructorOnly<int> now compiles and runs (it was -2 before).
        Accept(nameof(Kernels.RejectStandaloneConstructor), "standalone constructor constraint",
            Kernels.RejectStandaloneConstructor(null));

        void Accept(string name, string label, int expected)
        {
            byte[] entries = Manifest(name);
            int length = CompilerExports.CompileBundleDetailed(bundle, entries, output, location);
            if (length < 1)
                throw new InvalidOperationException($"{name} returned {length} at [{string.Join(", ", location)}].");
            cases.Add(new
            {
                module = "BootstrapLibrary", method = "CompileBundle", fixture = "nonnullable constraint " + label,
                inputs = new[] { Encode(bundle), Encode(entries) },
                generated = new { capacity, bundle = true, arguments = new object[] { null },
                    hex = Convert.ToHexString(output.AsSpan(0, length)).ToLowerInvariant() },
                expected
            });
        }

        void Reject(byte[] image, string name, string label)
        {
            // A Cecil rewrite may renumber MethodDefs (ImageRows), so the row comes from the image.
            byte[] bytes = BundleCases.Pack(image, dependency);
            int row = ImageRows.Find(image, typeof(Kernels), name);
            byte[] manifest = Manifest(row);
            int[] diagnostic = [0, row, -1];
            Array.Fill(output, (byte)0xa5);
            int status = CompilerExports.CompileBundleDetailed(bytes, manifest, output, location);
            if (status != -2 || !location.SequenceEqual(diagnostic) || output.Any(value => value != 0xa5))
                throw new InvalidOperationException($"{label} returned {status} at [{string.Join(", ", location)}].");
            cases.Add(new
            {
                module = "BootstrapLibrary", method = "CompileBundle", fixture = "nonnullable constraint " + label,
                inputs = new[] { Encode(bytes), Encode(manifest) },
                generated = new { capacity, bundle = true, arguments = Array.Empty<int>(), reject = true, diagnostic },
                expected = status
            });
        }
    }

    private static byte[] EncodeReference(byte[] image, string name)
    {
        using var assembly = Cecil.AssemblyDefinition.ReadAssembly(new MemoryStream(image));
        var module = assembly.MainModule;
        var method = module.GetType(typeof(Kernels).FullName).Methods.Single(candidate => candidate.Name == name);
        var type = (Cecil.GenericInstanceType)method.Parameters[0].ParameterType;
        type.GenericArguments[0] = module.TypeSystem.String;
        using var output = new MemoryStream();
        assembly.Write(output);
        return output.ToArray();
    }

    private static void AssertClrReferenceFailure(byte[] image, byte[] dependency, string name)
    {
        var context = new AssemblyLoadContext("Nonnullable value constraint oracle", isCollectible: true);
        try
        {
            context.LoadFromStream(new MemoryStream(dependency));
            var entry = context.LoadFromStream(new MemoryStream(image)).GetType(typeof(Kernels).FullName!)!.GetMethod(name)!;
            entry.Invoke(null, [null]);
            throw new InvalidOperationException("The CLR accepted String under a non-nullable value constraint.");
        }
        catch (TypeLoadException) { }
        catch (TargetInvocationException error) when (error.InnerException is TypeLoadException) { }
        finally { context.Unload(); }
    }

    private static int Row(string name) => typeof(Kernels).GetMethod(name)!.MetadataToken & 0xffffff;

    private static byte[] Manifest(string name) => Manifest(Row(name));

    private static byte[] Manifest(int row)
    {
        byte[] entries = new byte[11];
        BinaryPrimitives.WriteInt32LittleEndian(entries, row);
        entries[4] = 3;
        "run"u8.CopyTo(entries.AsSpan(8));
        return entries;
    }

    private static object Encode(byte[] bytes) => new { bytes = Array.ConvertAll(bytes, value => (int)value) };
}
