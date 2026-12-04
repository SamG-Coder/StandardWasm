using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Metadata;
using System.Text;
using BootstrapLibrary;

namespace WinFormsCensus;

/// <summary>
/// The portable compiler's own result for one export. Location follows
/// CompileLocation: bundle index, one-based MethodDef row, IL offset or -1. Capacity: the output size the
/// compile ended at (after any -3 retries), 0 when unknown.
/// </summary>
internal sealed record Verdict(int Status, MethodId? Site, int Offset, double Milliseconds, int Capacity = 0);

/// <summary>Decision 0180: one trapped method, its located site and the message its stub throws.</summary>
internal sealed record TrapSite(MethodId Method, MethodId? Site, int Offset, string Message);

/// <summary>Decision 0180: a trapping whole-program build: the module (or the stop), and its traps.</summary>
internal sealed record TrapBuild(int Status, byte[]? Module, Verdict Stop, List<TrapSite> Traps, double Milliseconds, int Capacity);

/// <summary>
/// Runs the same portable compiler sources that the self-hosted Wasm module is
/// built from (src/PortableCompiler + src/AssemblyReader via the bootstrap
/// library) natively on the CLR. Each reached method is compiled as the only
/// export of a bundle whose main image is the method's own assembly. The
/// compiler lowers the export first and then its callees in registration
/// order, so a failure located in a different method means the export's own
/// body lowered and the first blocker is in its closure.
/// </summary>
internal sealed class CompilerVerdicts
{
    private readonly AssemblySet _set;
    private readonly List<LoadedAssembly> _pack;
    private readonly ConcurrentDictionary<int, byte[]> _bundles = new();
    private static readonly byte[] RunName = Encoding.ASCII.GetBytes("run");
    private static readonly byte[] HostDataName = Encoding.ASCII.GetBytes("\0setAppContextData");

    public CompilerVerdicts(AssemblySet set, List<LoadedAssembly> pack)
    {
        _set = set;
        _pack = pack;
    }

    public IReadOnlyList<LoadedAssembly> Pack => _pack;

    /// <summary>[main, then every other pack assembly in pack order].</summary>
    public List<LoadedAssembly> Order(int mainAssembly)
    {
        var order = new List<LoadedAssembly> { _set.All[mainAssembly] };
        order.AddRange(_pack.Where(a => a.Index != mainAssembly));
        return order;
    }

    private byte[] Bundle(int mainAssembly) => _bundles.GetOrAdd(mainAssembly, main =>
    {
        using var stream = new MemoryStream();
        foreach (LoadedAssembly assembly in Order(main))
        {
            stream.Write(BitConverter.GetBytes(assembly.Bytes.Length));
            stream.Write(assembly.Bytes);
        }
        return stream.ToArray();
    });

    /// <summary>startCapacity: an output size known to be needed (a -3 retry repeats every demand pass).</summary>
    public Verdict Compile(MethodId method, int startCapacity = 256 << 10)
    {
        var entries = new byte[8 + RunName.Length];
        BitConverter.GetBytes(method.Row).CopyTo(entries, 0);
        BitConverter.GetBytes(RunName.Length).CopyTo(entries, 4);
        RunName.CopyTo(entries, 8);
        byte[] bundle = Bundle(method.Assembly);
        int[] location = CompilerExports.CreateDiagnostic();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int capacity = Math.Min(Math.Max(256 << 10, startCapacity), 64 << 20), status;
        while (true)
        {
            status = CompilerExports.CompileBundleDetailed(bundle, entries, new byte[capacity], location);
            // -3 is a workspace capacity report; the output length sizes the workspace.
            if (status != -3 || capacity >= 64 << 20) break;
            capacity *= 4;
        }
        clock.Stop();
        MethodId? site = null;
        if (status <= 0 && location[0] >= 0 && location[1] > 0)
        {
            List<LoadedAssembly> order = Order(method.Assembly);
            if (location[0] < order.Count) site = new MethodId(order[location[0]].Index, location[1]);
        }
        else if (status <= 0 && location[0] >= 0)
        {
            List<LoadedAssembly> order = Order(method.Assembly);
            if (location[0] < order.Count) site = new MethodId(order[location[0]].Index, 0);
        }
        return new Verdict(status, site, location[2], clock.Elapsed.TotalMilliseconds, capacity);
    }

    /// <summary>The bundle and entry table a trapping build of this entry compiles, as tools/CompileTiming reads them.</summary>
    public (byte[] Bundle, byte[] Entries) TrapInputs(MethodId method)
    {
        // Decision 0232: also request "\0setAppContextData" (row 0), which the launcher calls before run as hostfxr
        // sets APP_CONTEXT_BASE_DIRECTORY.
        var entries = new byte[8 + RunName.Length + 8 + HostDataName.Length];
        BitConverter.GetBytes(method.Row).CopyTo(entries, 0);
        BitConverter.GetBytes(RunName.Length).CopyTo(entries, 4);
        RunName.CopyTo(entries, 8);
        BitConverter.GetBytes(HostDataName.Length).CopyTo(entries, 8 + RunName.Length + 4);
        HostDataName.CopyTo(entries, 8 + RunName.Length + 8);
        return (TrapBundle(method.Assembly), entries);
    }

    // Decision 0059 (#232, lane C3b): the trapping build runs as a launch, where every assembly is loaded from its file
    // (the publish or the shared framework), so it carries each image's basename in the module-origin (SMO1) format,
    // as the launcher's own packEntry does. The CLR then gives Module.Name that basename, which
    // Application.EnableVisualStyles passes to GetModuleHandle to find System.Windows.Forms.dll's theming manifest;
    // without it Module.Name is "<Unknown>" and visual styles silently stay off. The per-method census verdicts keep
    // the legacy bundle: their results don't depend on module names.
    private byte[] TrapBundle(int mainAssembly)
    {
        using var stream = new MemoryStream();
        stream.Write(BitConverter.GetBytes(0));
        stream.Write(BitConverter.GetBytes(0x314f4d53u)); // SMO1
        foreach (LoadedAssembly assembly in Order(mainAssembly))
        {
            string name = System.IO.Path.GetFileName(assembly.Path);
            stream.Write(BitConverter.GetBytes(assembly.Bytes.Length));
            stream.Write(BitConverter.GetBytes(name.Length * 2));
            stream.Write(assembly.Bytes);
            stream.Write(Encoding.Unicode.GetBytes(name));
        }
        return stream.ToArray();
    }

    /// <summary>Compiles one entry with CompileBundleTrapping (decision 0180).</summary>
    // instructionMethods (decision 0221 amendment): (assembly name, MethodDef row) pairs that take instruction traps, such as
    // the startup trace's executed trapped methods; null keeps whole-method traps everywhere.
    public TrapBuild CompileTrapping(MethodId method, bool collectStops = false, int startCapacity = 0,
        IReadOnlyList<(string Assembly, int Row)>? instructionMethods = null)
    {
        (byte[] bundle, byte[] entries) = TrapInputs(method);
        int[]? allowlist = null;
        if (instructionMethods != null)
        {
            List<LoadedAssembly> bundleOrder = Order(method.Assembly);
            var pairs = new List<int>();
            foreach ((string assembly, int row) in instructionMethods)
            {
                int index = bundleOrder.FindIndex(loaded => string.Equals(loaded.Name, assembly, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) { pairs.Add(index); pairs.Add(row); }
            }
            allowlist = new int[1 + pairs.Count];
            allowlist[0] = pairs.Count / 2;
            pairs.CopyTo(allowlist, 1);
        }
        int[] location = CompilerExports.CreateDiagnostic();
        int[] warnings = CompilerExports.CreateTrapWarnings(65536);
        var messages = new byte[64 << 20];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The compiler's workspaces scale with the output buffer (about 40 bytes per output byte:
        // int[output.Length] signature, frame and virtual-type tables, the globals table, dispatch),
        // so a 256 MB retry asks for over 10 GB. A -3 retry also repeats every demand pass. Discovery
        // mode reaches far more methods than a plain trapping build (its last pass outgrew 64 MB on
        // WinForms), so it starts at 128 MB, about 5 GB of workspace, and stops there.
        // startCapacity: the output size a previous run of this entry reached (traps.json "capacity"), so a
        // rerun does not repeat every demand pass in -3 retries.
        int capacity = collectStops ? 128 << 20 : Math.Min(Math.Max(4 << 20, startCapacity), 256 << 20), status;
        byte[] output;
        while (true)
        {
            output = new byte[capacity];
            status = collectStops
                ? CompilerExports.CompileBundleCollectingStops(bundle, entries, output, location, warnings, messages)
                : allowlist != null
                    ? CompilerExports.CompileBundleTrappingWithInstructionTraps(bundle, entries, output, location, warnings, messages, allowlist)
                    : CompilerExports.CompileBundleTrapping(bundle, entries, output, location, warnings, messages);
            if (status != -3 || capacity >= (collectStops ? 128 << 20 : 256 << 20)) break;
            capacity *= 4;
        }
        clock.Stop();
        List<LoadedAssembly> order = Order(method.Assembly);
        MethodId? Map(int assembly, int row) =>
            assembly >= 0 && assembly < order.Count ? new MethodId(order[assembly].Index, row) : null;
        var traps = new List<TrapSite>();
        int count = Math.Min(warnings[0], (warnings.Length - 1) / 6), at = 0;
        for (int i = 0; i < count; i++)
        {
            int b = 1 + 6 * i;
            string message = Encoding.ASCII.GetString(messages, at, warnings[b + 5]);
            at += warnings[b + 5];
            // A GetType() table trap has method row 0, and its site row is a TypeDef, not a method.
            traps.Add(new TrapSite(Map(warnings[b], warnings[b + 1])!.Value,
                warnings[b + 1] > 0 && warnings[b + 3] > 0 ? Map(warnings[b + 2], warnings[b + 3]) : null,
                warnings[b + 4], message));
        }
        var stop = new Verdict(status, status > 0 ? null : Map(location[0], Math.Max(location[1], 0)), location[2], clock.Elapsed.TotalMilliseconds);
        return new TrapBuild(status, status > 0 ? output[..status] : null, stop, traps, clock.Elapsed.TotalMilliseconds, capacity);
    }

    /// <summary>
    /// The export boundary rejects interface, value-type and typed-null
    /// parameters and value-type results before lowering. Such a method can
    /// still be judged as a callee of another export, but not as its own root.
    /// </summary>
    /// <summary>Whether the method declares a System.Type parameter (see TypeParameterExport).</summary>
    public bool HasTypeParameter(MethodId method)
    {
        MethodDefinition definition = _set.Definition(method);
        MethodSignature<string> signature = Signatures.Decode(_set, _set.All[method.Assembly], definition.Signature);
        return signature.ParameterTypes.Any(p => p == "System.Type");
    }

    /// <summary>
    /// #329 (G8): a virtual method with an IL body, compiled as its own export. Export registration does
    /// not allow virtual bodies (MethodCompiler.MethodShape's first check, `!allowVirtual && Virtual`),
    /// so the root fails at method level before anything about the body is examined. The program
    /// reaches these bodies through dispatch, which does allow them, so the export has no verdict.
    /// Abstract, runtime-implemented and internal-call methods keep their own categories.
    /// </summary>
    public bool IsVirtualExportRoot(MethodId method)
    {
        MethodDefinition definition = _set.Definition(method);
        return (definition.Attributes & MethodAttributes.Virtual) != 0 &&
            (definition.Attributes & MethodAttributes.Abstract) == 0 && definition.RelativeVirtualAddress != 0 &&
            (definition.ImplAttributes & MethodImplAttributes.CodeTypeMask) == MethodImplAttributes.IL &&
            (definition.ImplAttributes & MethodImplAttributes.InternalCall) == 0;
    }

    /// <summary>
    /// Whether a method-level failure of `method` compiled as its own export says nothing about its
    /// body: an export ABI rejection or a virtual root (#329, G8 and "other" artifacts).
    /// </summary>
    public bool IsUnjudgedExportRoot(MethodId method) => IsVirtualExportRoot(method) || ExportShapeRejected(method);

    public bool ExportShapeRejected(MethodId method)
    {
        MethodDefinition definition = _set.Definition(method);
        LoadedAssembly assembly = _set.All[method.Assembly];
        MethodSignature<string> signature = Signatures.Decode(_set, assembly, definition.Signature);
        if ((definition.Attributes & MethodAttributes.Static) == 0 && _set.TypeOf(method).IsValueType) return true;
        if (IsRejected(signature.ReturnType, true)) return true;
        return signature.ParameterTypes.Any(p => IsRejected(p, false));
    }

    private bool IsRejected(string type, bool result)
    {
        if (type == "Void" || type.EndsWith('*')) return false;
        // A byref parameter or result is a managed location, which the export boundary rejects
        // (MethodCompiler's export check: IsManagedLocation/IsValueLocation), e.g. `ref __DTString`.
        if (type.EndsWith('&')) return true;
        string name = type.Split('<')[0].Split(" modreq")[0];
        if (name.EndsWith("[]")) return false;
        // A nested type is `Outer/Inner` (Signatures.Decode): find the outer type, then each nested name.
        string[] path = name.Split('/');
        foreach (LoadedAssembly assembly in _set.All)
        {
            int dot = path[0].LastIndexOf('.');
            string ns = dot < 0 ? "" : path[0][..dot], simple = dot < 0 ? path[0] : path[0][(dot + 1)..];
            if (!assembly.TopLevelTypes.ContainsKey((ns, simple))) continue;
            TypeId? id = _set.FindType(assembly, ns, simple);
            for (int i = 1; id is not null && i < path.Length; i++) id = _set.FindNestedType(id.Value, path[i]);
            if (id is null) return false;
            TypeFacts info = _set.Type(id.Value);
            return info.IsValueType || (!result && info.IsInterface);
        }
        // Primitive names (Int32, Boolean, ...) and generic parameters map to
        // compiler scalars or references at the export boundary.
        return false;
    }
}
