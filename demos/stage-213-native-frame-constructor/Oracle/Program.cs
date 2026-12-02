using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using NativeFrameConstructor;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
Func<int>[] cases = [Probe.PointerArgument, Probe.ZeroArgument, Probe.LoadedArgument, Probe.IndependentOwners,
    Probe.ReinitializeBorrowedOwner, Probe.SideEffectDiagnostic, Probe.TypeInitializerDiagnostic];
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { typeof(object).Assembly.Location },
    cases = cases.Select(run =>
    {
        int row = run.Method.MetadataToken & 0xffffff;
        // The constructor's extra observable call is rejected in the case itself. The declaring
        // type initializer is rejected where the compiler would fold the static borrow helper:
        // InitializedScope.Borrow's field borrow at IL_0001 (42a45e49, as Stage 214 expects).
        int[]? location = run.Method.Name switch
        {
            nameof(Probe.SideEffectDiagnostic) => [0, row, 6],
            nameof(Probe.TypeInitializerDiagnostic) => [0,
                typeof(InitializedScope).GetMethod(nameof(InitializedScope.Borrow))!.MetadataToken & 0xffffff, 1],
            _ => null
        };
        return new
        {
            name = run.Method.Name, row, expected = run(), memory = location is null,
            rejection = location is null ? null : new { status = -2, location }
        };
    })
}));
