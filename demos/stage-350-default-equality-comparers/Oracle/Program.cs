using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using DefaultEqualityComparerFixture;

if (IntPtr.Size != 4) throw new InvalidOperationException("Expected Windows x86 CLR.");
var cases = new (Func<int> Run, object Comparer, Type Template, Type Argument)[]
{
    (Probe.Strings, EqualityComparer<string>.Default, null, null),
    (Probe.EquatableValues, EqualityComparer<Bucket>.Default, typeof(string), typeof(Bucket)),
    (Probe.NullableValues, EqualityComparer<Bucket?>.Default, typeof(int), typeof(Bucket)),
    (Probe.EnumValues, EqualityComparer<Severity>.Default, null, typeof(Severity)),
    (Probe.ObjectFallback, EqualityComparer<NamedValue>.Default, typeof(object), typeof(NamedValue)),
    (Probe.CachedIdentity, EqualityComparer<Bucket>.Default, typeof(string), typeof(Bucket))
};
var coreAssembly = typeof(object).Assembly;
var runtimeType = coreAssembly.GetType("System.RuntimeType", throwOnError: true);
var activate = typeof(RuntimeTypeHandle).GetMethod("CreateInstanceForAnotherGenericParameter",
    BindingFlags.NonPublic | BindingFlags.Static, [runtimeType, runtimeType]);
if (activate == null) throw new InvalidOperationException("The CoreCLR activation wrapper was not found.");

// Confirm the real wrapper accepts both open definitions and closed templates.
foreach (var test in cases)
{
    if (test.Argument == null) continue;
    var definition = test.Comparer.GetType().GetGenericTypeDefinition();
    var template = test.Template == null ? definition : definition.MakeGenericType(test.Template);
    var constructed = activate.Invoke(null, [template, test.Argument]);
    if (constructed.GetType() != test.Comparer.GetType() || ReferenceEquals(constructed, test.Comparer))
        throw new InvalidOperationException("Unexpected activation for " + test.Run.Method.Name);
}

string core = typeof(object).Assembly.Location;
string runtime = Path.GetDirectoryName(core);
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    runtime = Environment.Version.ToString(),
    assembly = typeof(Probe).Assembly.Location,
    dependencies = new[] { Path.Combine(runtime, "netstandard.dll"), Path.Combine(runtime, "System.Runtime.dll"),
        Path.Combine(runtime, "System.Collections.dll"), Path.Combine(runtime, "System.Numerics.Vectors.dll"), core },
    cases = cases.Select(test => new
    {
        name = test.Run.Method.Name,
        row = test.Run.Method.MetadataToken & 0xffffff,
        expected = test.Run(),
        comparer = test.Comparer.GetType().Name,
        rejection = ExpectedDiagnostic(test.Run.Method.Name)
    })
}));

// The linker's exact diagnostic in the first reachable comparer method it cannot compile.
// - Strings: GenericEqualityComparer<string>.Equals IL 19 is `constrained. T callvirt IEquatable<T>.Equals` with
//   T = String, a reference type, so the call dispatches on a String receiver through an interface slot. Since #548
//   (Stage 578) that is a located -2 (StackDepths.StringAsInterface: no interface-dispatch String arm yet) rather than
//   the earlier -1. It stays unsupported, now with the precise status.
object ExpectedDiagnostic(string fixture)
{
    var target = fixture switch
    {
        nameof(Probe.Strings) => ("GenericEqualityComparer", "Equals", -2, 19),
        // Stage 702 (compiler-structure, de192cc3) reads hasValue for IL 1's `box !T; brfalse` null test, so the stop
        // moves to IL 19: `ldarga.s 1; ldarg.2; box !T` feeding `constrained. Nullable<Bucket> callvirt Equals(object)`,
        // a Nullable<T> box used as an object argument. Boxing Nullable<T> as a value stays diagnosed (Stage 790 lowers
        // only isinst and unbox.any Nullable<T>).
        nameof(Probe.NullableValues) => ("ObjectEqualityComparer", "Equals", -2, 19),
        // Swarm G4 (Stage 683): Equals on one enum T is now exact (`x.Equals((object)y)` becomes ceq), so the stop moves
        // to the GetHashCode of this ushort enum, which narrow enums keep diagnosed.
        nameof(Probe.EnumValues) => ("EnumEqualityComparer", "GetHashCode", -2, 2),
        // ObjectFallback compiles since decision 0163 bound the root Object.GetHashCode slot (#453).
        _ => (null, null, 0, 0)
    };
    if (target.Item1 == null) return null;
    var declaring = coreAssembly.GetType("System.Collections.Generic." + target.Item1 + "`1", throwOnError: true);
    int parameters = target.Item2 == "Equals" ? 2 : 1;
    var method = declaring.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Single(candidate => candidate.Name == target.Item2 && candidate.GetParameters().Length == parameters);
    return new { status = target.Item3, location = new[] { 5, method.MetadataToken & 0xffffff, target.Item4 } };
}
