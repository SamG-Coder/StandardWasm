using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.ObjectLayouts;

namespace PortableCompiler
{
    // #232 startup row (first JIT #253): Activator.CreateInstance<T>() for a reference T, as
    // SafeHandleMarshaller<SafeRegistryHandle>.ManagedToUnmanagedOut's constructor calls it. The CLR allocates T through
    // RuntimeType.CreateInstanceOfT's ActivatorCache (an uninitialized object plus a function pointer to the default
    // constructor) and wraps a constructor exception in TargetInvocationException. FrameworkBodies replaces
    // CreateInstance<T>'s body with that wrap around the one call (see ActivatorCreateInstance there); this lowers
    //
    //     ldtoken X; call Type.GetTypeFromHandle; castclass RuntimeType; callvirt RuntimeType::CreateInstanceOfT
    //
    // to `newobj X::.ctor()` when X is a closed, concrete class with a public parameterless constructor. The three
    // receiver records become Nop. Every other shape keeps the call, and a value type, an abstract class or a class
    // without that constructor (the CLR's MissingMethodException) stays the located -2.
    internal static class DefaultActivation
    {
        // RuntimeType::CreateInstanceOfT(): instance object (), declared by CoreLib's System.RuntimeType.
        internal static bool IsCreateInstanceOfT(byte[] image, int[] layout, int[] heaps, int row)
        {
            int flags = MethodDefinitions.ReadColumn(image, layout, row, 2);
            if ((flags & 0x10) != 0 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "CreateInstanceOfT"))
                return false;
            int owner = Owner(image, heaps, layout, row, false);
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            // Blob 03 20 00 1C: length 3, HASTHIS, no parameters, object.
            return owner > 0 && RuntimeTypeMetadata.IsRuntimeTypeDefinition(image, heaps, layout, owner << 2) &&
                blob > 0 && blob <= heaps[1] - 4 && U32(image, (uint)(heaps[0] + blob)) == 0x1C002003;
        }

        // Rewrites the call at `slot` into the constructor's newobj and returns the new function count; -2 for any
        // other shape.
        internal static int Lower(BundleImages bundle, int[] objects, int[] globals, int[] records, int slot, int[] clauses,
            int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets,
            int[] signatures, int functions)
        {
            int cast = RuntimeTypeRelations.Previous(records, slot, clauses);
            if (cast < 0 || records[cast] != BranchIl.CastClass || records[cast + 1] != RuntimeTypeMetadata.Type) return -2;
            int conversion = RuntimeTypeRelations.Previous(records, cast, clauses);
            if (conversion < 0 || records[conversion] != BranchIl.TypeFromHandle) return -2;
            int token = RuntimeTypeRelations.Previous(records, conversion, clauses);
            if (token < 0 || records[token] != BranchIl.LoadTypeToken) return -2;
            int type = RuntimeTypeRelations.Nominal(bundle, objects, globals, records[token + 1], true);
            if (type < FirstClass || IsAbstract(objects, type)) return -2;
            int owner = AssemblyOf(objects, type);
            byte[] image = bundle.Get(owner);
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int constructor = GenericActivationMetadata.PublicDefaultConstructor(image, layout, heaps, TypeDef(objects, type));
            if (constructor <= 0) return -2;
            // A nongeneric constructor uses context zero; a closed generic class's uses its layout.
            int context = ArgumentCount(objects, type) > 0 ? type : 0;
            int function = MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, owner, constructor, context);
            if (function < 0)
            {
                functions = MethodCompiler.Register(bundle, image, layout, heaps, owner, constructor, context,
                    owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
                function = functions - 1;
            }
            if (arities[function] != 1 || signatures[offsets[function]] != SignatureTypes.Void ||
                signatures[offsets[function] + 1] != type)
                return -2;
            // [RuntimeType] -> [X]: the type token, its conversion and the cast push nothing now.
            records[token] = BranchIl.Nop;
            records[conversion] = BranchIl.Nop;
            records[cast] = BranchIl.Nop;
            records[slot] = BranchIl.NewObject;
            records[slot + 1] = function;
            records[slot + 3] = 0;
            return functions;
        }
    }
}
