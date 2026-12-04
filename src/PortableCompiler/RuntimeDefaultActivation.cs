using PeLibrary;
using static PeLibrary.ImageBytes;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;

namespace PortableCompiler
{
    // Decision 0228 (lane A, Stage 815, #232 row #253): Activator.CreateInstance(Type) on a Type descriptor.
    //
    // CoreLib's public CreateInstance(Type) and CreateInstance(Type, bool nonPublic) call the internal
    //   static object CreateInstance(Type type, bool nonPublic, bool wrapExceptions)
    // whose body runs RuntimeType.CreateInstanceDefaultCtor (an ActivatorCache over the runtime's method table). A Type
    // value here is a canonical descriptor, so that call is replaced by one module function, written at module end, that
    // compares the argument with every descriptor the program publishes (as RuntimeGenericActivation does for one generic
    // template) and, for a concrete class with a parameterless constructor:
    //   - a non-public constructor needs nonPublic, as RuntimeType's lookup does (BindingFlags.NonPublic);
    //   - allocates the class and runs that constructor;
    //   - with wrapExceptions, a managed exception from the constructor becomes TargetInvocationException(e).
    // Discovery publishes descriptors as it goes (typeof, attribute and generic-argument types); Expand registers each new
    // case's constructor (and the allocation, so virtual dispatch sees the class) until no new descriptor appears. A class
    // known only through GetType() publishes its descriptor at module end (RuntimeObjectTypes) and gets no case: making
    // every allocated class activatable compiles every allocated class's parameterless constructor, which allocates more
    // classes, and that closure exhausted the function table in Stage 815's first measurement.
    //
    // Everything else traps, naming the first call site's check trap in a trapping build, never a guessed object: a null
    // type (ArgumentNullException), a descriptor without a case (a value type, whose boxed default the CLR returns; an
    // abstract class, an interface or a class without a parameterless constructor, MissingMethodException; a finalizable
    // class; an array or primitive vector; a class whose descriptor only GetType() publishes), a non-public constructor without nonPublic (MissingMethodException), and a
    // wrapped exception that has no object.
    internal sealed class RuntimeDefaultActivation
    {
        internal int Function = -1;
        internal int Check, TrapGlobal = -1;
        internal int WrapConstructor = -1, WrapClass, WrapException;
        private int scanned, count;
        private int[] cases = new int[16];
        private const int Width = 4; // descriptor global, class layout, constructor function, public

        internal const string CheckMessage =
            "Activator.CreateInstance(Type) traps for a null type, for a type without a parameterless constructor the program " +
            "can reach (a value type, abstract class, interface, array or finalizable class), for a non-public constructor " +
            "without nonPublic, and when the constructor raises an exception without an object to wrap";

        // CoreLib's `static object System.Activator::CreateInstance(class System.Type, bool, bool)`.
        internal static bool IsCore(byte[] image, int[] layout, int[] heaps, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || row < 1 || row > counts[6]) return false;
            int flags = MethodDefinitions.ReadColumn(image, layout, row, 2);
            if ((flags & 0x10) == 0 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), "CreateInstance")) return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            // 00 03 1C 12 <Type, compressed> 02 02: static, three parameters, object (Type, bool, bool)
            if (size < 7 || size > end - at || image[at] != 0 || image[at + 1] != 3 || image[at + 2] != 0x1c ||
                image[at + 3] != 0x12) return false;
            int typeToken = CompressedUnsigned(image, at + 4, at + size, next);
            if (typeToken < 0 || next[0] + 2 != at + size || image[next[0]] != 2 || image[next[0] + 1] != 2) return false;
            if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int owner = Owner(image, heaps, layout, row, false);
            return NamedDefinition(image, heaps, layout, counts, first, owner, "System", "Activator");
        }

        internal int Expand(BundleImages bundle, int[] objects, int[] globals, int[] owners, int[] rows, int[] contexts,
            int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures, int functions,
            FinalizerSlots finalizers, VirtualDispatch dispatch)
        {
            if (Function < 0) return functions;
            var finalizer = new int[2];
            var layout = new int[4];
            var heaps = new int[8];
            while (scanned < globals[0])
            {
                int global = scanned++;
                int type = RuntimeTypeRelations.Nominal(bundle, objects, globals, global, true);
                if (type == -1) return -1;
                if (type < FirstClass || IsAbstract(objects, type) || IsInterface(objects, type)) continue;
                if (finalizers != null && finalizers.Includes(bundle, objects, type, finalizer) != 0) continue;
                int owner = AssemblyOf(objects, type), row = TypeDef(objects, type);
                if (owner < 0 || owner >= bundle.Count || row < 2) continue;
                byte[] image = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                int constructor = DefaultConstructor(image, layout, heaps, row);
                if (constructor <= 0) continue;
                int context = ArgumentCount(objects, type) > 0 ? type : 0;
                int target = MethodCompiler.Lookup(owners, rows, contexts, bases, indices, functions, owner, constructor, context);
                if (target < 0)
                {
                    functions = MethodCompiler.Register(bundle, image, layout, heaps, owner, constructor, context,
                        owners, rows, contexts, bases, indices, arities, offsets, signatures, objects, functions);
                    if (functions < 0) return functions;
                    target = functions - 1;
                }
                if (arities[target] != 1 || signatures[offsets[target]] != SignatureTypes.Void || signatures[offsets[target] + 1] != type)
                    continue;
                dispatch.AddAllocation(type);
                if (count + Width > cases.Length)
                {
                    var grown = new int[cases.Length * 2];
                    for (int i = 0; i < count; i++) grown[i] = cases[i];
                    cases = grown;
                }
                cases[count++] = global;
                cases[count++] = type;
                cases[count++] = target;
                cases[count++] = (MethodDefinitions.ReadColumn(image, layout, constructor, 2) & 7) == 6 ? 1 : 0;
            }
            return functions;
        }

        // The class's `instance void .ctor()` of any accessibility, or 0.
        private static int DefaultConstructor(byte[] image, int[] layout, int[] heaps, int type)
        {
            var range = new int[2];
            if (MethodRange(image, heaps, layout, type, range) < 0) return 0;
            var cursor = new int[1];
            for (int row = range[0]; row < range[1]; row++)
            {
                if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) != 0 || !IsConstructor(image, heaps, layout, row)) continue;
                int end = SignatureReader.ReadInstance(image, heaps, MethodDefinitions.ReadColumn(image, layout, row, 4), 0, cursor);
                if (end >= 0 && SignatureReader.TakeElement(image, cursor, end, SignatureReader.Void) && cursor[0] == end) return row;
            }
            return 0;
        }

        // (type, nonPublic, wrapExceptions) -> object.
        internal int Write(byte[] code, int used, int[] offsets, int[] sizes, int hostImports, int rootCount)
        {
            const int type = 0, nonPublic = 1, wrap = 2, created = 3, failure = 4, frame = 5, caught = 6, wrapper = 7;
            offsets[Function] = used;
            if (code.Length - used < 64 + 256 * (count / Width + 1)) return -3;
            code[used++] = 4; // local groups
            code[used++] = 1; code[used++] = 0x6d; // created
            code[used++] = 1; code[used++] = ExceptionDispatchWasm.ExceptionReference; // failure
            code[used++] = 1; code[used++] = 0x7f; // frame
            code[used++] = 2; code[used++] = 0x6d; // caught, wrapper
            used = Local(code, used, 0x20, type);
            code[used++] = 0xd1; // ref.is_null: ArgumentNullException
            code[used++] = 0x04; code[used++] = 0x40;
            used = Trap(code, used);
            code[used++] = 0x0b;
            for (int start = 0; start < count; start += Width)
            {
                int layoutType = cases[start + 1];
                used = Local(code, used, 0x20, type);
                code[used++] = 0x23;
                used = WasmBinary.Unsigned(code, used, cases[start]);
                code[used++] = 0xd3; // the canonical descriptor
                code[used++] = 0x04; code[used++] = 0x40;
                if (cases[start + 3] == 0)
                {
                    // A non-public constructor needs nonPublic (the CLR's MissingMethodException otherwise).
                    used = Local(code, used, 0x20, nonPublic);
                    code[used++] = 0x45;
                    code[used++] = 0x04; code[used++] = 0x40;
                    used = Trap(code, used);
                    code[used++] = 0x0b;
                }
                used = Gc(code, used, 1, layoutType); // struct.new_default
                used = Local(code, used, 0x21, created);
                if (rootCount >= 0)
                {
                    used = RootStackWasm.Enter(code, used, rootCount, frame, 1);
                    used = RootStackWasm.Store(code, used, frame, 0, created);
                }
                // block $failure (result exnref); try_table (catch_all_ref $failure): run the constructor
                code[used++] = 0x02; code[used++] = ExceptionDispatchWasm.ExceptionReference;
                code[used++] = 0x1f; code[used++] = 0x40; code[used++] = 1;
                code[used++] = 0x03; code[used++] = 0; // catch_all_ref
                used = Local(code, used, 0x20, created);
                code[used++] = 0xfb; code[used++] = 22; // ref.cast to the constructor receiver
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(layoutType));
                code[used++] = 0x10;
                used = WasmBinary.Unsigned(code, used, hostImports + cases[start + 2]);
                if (rootCount >= 0) used = RootStackWasm.Leave(code, used, rootCount, frame);
                used = Local(code, used, 0x20, created);
                code[used++] = 0x0f; // return the new object
                code[used++] = 0x0b; // end try_table
                code[used++] = 0x00;
                code[used++] = 0x0b; // end $failure: the constructor's exception
                used = Local(code, used, 0x21, failure);
                if (rootCount >= 0) used = RootStackWasm.Leave(code, used, rootCount, frame);
                used = Local(code, used, 0x20, wrap);
                code[used++] = 0x04; code[used++] = 0x40;
                // block $other; block $object (result eqref); try_table (catch $object -> 0) (catch_all -> 1): rethrow
                code[used++] = 0x02; code[used++] = 0x40;
                code[used++] = 0x02; code[used++] = 0x6d;
                code[used++] = 0x1f; code[used++] = 0x40; code[used++] = 2;
                code[used++] = 0x00; code[used++] = ExceptionTagsWasm.ObjectTag; code[used++] = 0;
                code[used++] = 0x02; code[used++] = 1;
                used = Local(code, used, 0x20, failure);
                code[used++] = 0x0a; // throw_ref
                code[used++] = 0x0b; // end try_table
                code[used++] = 0x00;
                code[used++] = 0x0b; // end $object
                used = Local(code, used, 0x21, caught);
                if (WrapConstructor < 0) used = Trap(code, used);
                else
                {
                    // throw new TargetInvocationException((Exception)caught)
                    code[used++] = 0xfb; code[used++] = 1; // struct.new_default
                    used = WasmBinary.Unsigned(code, used, WasmBinary.HeapType(WrapClass));
                    used = Local(code, used, 0x22, wrapper);
                    code[used++] = 0xfb; code[used++] = 0x17;
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(WrapClass));
                    used = Local(code, used, 0x20, caught);
                    code[used++] = 0xfb; code[used++] = 0x17;
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(WrapException));
                    code[used++] = 0x10;
                    used = WasmBinary.Unsigned(code, used, hostImports + WrapConstructor);
                    used = Local(code, used, 0x20, wrapper);
                    used = ExceptionTagsWasm.Throw(code, used, ExceptionTagsWasm.ObjectTag);
                }
                code[used++] = 0x0b; // end $other: an exception without an object
                used = Trap(code, used);
                code[used++] = 0x0b; // end if wrap
                used = Local(code, used, 0x20, failure);
                code[used++] = 0x0a; // throw_ref: unwrapped
                code[used++] = 0x0b; // end if descriptor
            }
            used = Trap(code, used); // no case for this descriptor
            code[used++] = 0x0b;
            sizes[Function] = used - offsets[Function];
            return used;
        }

        private int Trap(byte[] code, int used)
        {
            if (TrapGlobal >= 0 && Check > 0)
            {
                used = Const(code, used, Check);
                code[used++] = 0x24; // global.set "\0trapMethod"
                used = WasmBinary.Unsigned(code, used, TrapGlobal);
            }
            code[used++] = 0x00;
            return used;
        }
    }
}
