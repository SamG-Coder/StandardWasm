using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // MethodCompiler, the function table: registering and looking up compiled functions by
    // (assembly, MethodDef, closed declaring layout), and the method shape each one is compiled with.
    internal static partial class MethodCompiler
    {
        // A function is identified by (assembly, MethodDef, closed declaring
        // layout). Nongeneric definitions use context zero and the dense
        // per-row index; specialized bodies are found by their full key.
        internal static int Lookup(int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int functions,
            int owner, int row, int context)
        {
            if (context == 0) return indices[bases[owner] + row] - 1;
            for (int function = 0; function < functions; function++)
                if (contexts[function] == context && rows[function] == row && owners[function] == owner) return function;
            return -1;
        }

        internal static int Register(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int row,
            int context, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures,
            int[] objects, int functions, bool allowVirtual = false, bool initializer = false, int receiverOverride = 0,
            int[] methodArguments = null)
        {
            if (functions >= owners.Length) return -3;
            int offset = NextSignature(offsets, arities, functions);
            // A complemented context is the same method specialized for a traced receiver.
            int arity = MethodShape(bundle, image, layout, heaps, owner, row, NativeReceiverCalls.DeclaringContext(context),
                signatures, offset, objects, allowVirtual, initializer, receiverOverride, methodArguments);
            if (arity < 0) return arity;
            if (context < 0)
            {
                if (!IsValueMethod(image, layout, heaps, row, signatures, offset, arity, objects)) return -2;
                signatures[offset + 1] = ValueLocation(signatures[offset + 1]);
            }
            else if (NativeReceiverCalls.IsNativeKey(context))
            {
                if (!IsValueMethod(image, layout, heaps, row, signatures, offset, arity, objects)) return -2;
                signatures[offset + 1] = Native;
            }
            else if (context == CoreVersionByref.ContextKey)
            {
                if (arity != 1 || signatures[offset] != I32 || !IsValueLocation(signatures[offset + 1])) return -2;
                signatures[offset + 1] = Native;
            }
            owners[functions] = owner;
            rows[functions] = row;
            contexts[functions] = context;
            if (context == 0 && methodArguments == null) indices[bases[owner] + row] = functions + 1;
            arities[functions] = arity;
            offsets[functions] = offset;
            return functions + 1;
        }

        // Class slots have already resolved to an assembly-qualified layout.
        private static bool IsSharedBundleType(int type) =>
            IsScalar(type) || type == String || type == ObjectReference || type == NullPointer ||
            RuntimeTypeMetadata.IsStorage(type) || IsManagedLocation(type) || IsSpan(type) || IsArray(StackType(type)) || IsValueLocation(type) ||
            // The platform event types share a compiler-owned ABI across assemblies.
            // A Delegate slot currently holds only supported EventHandler values.
            type == EventArgsReference || type == EventHandlerReference || type == DelegateReference ||
            // Stage 220: delegate keys live in the bundle-wide registry, so every assembly agrees.
            DelegateShapes.IsKey(type) ||
            (type >= ObjectLayouts.FirstClass && type - ObjectLayouts.FirstClass < ObjectLayouts.MaxClasses);

        private static bool IsSharedBundleSignature(int[] types, int offset, int arity)
        {
            if (!IsSharedBundleType(types[offset]) && types[offset] != Void) return false;
            for (int index = 1; index <= arity; index++)
                if (!IsSharedBundleType(types[offset + index])) return false;
            return true;
        }

        private static int MethodShape(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int assembly, int row,
            int context, int[] types, int offset, int[] objects, bool allowVirtual, bool initializer, int receiverOverride,
            int[] methodArguments)
        {
            int attributes = MethodDefinitions.ReadColumn(image, layout, row, 2);
            int implementation = MethodDefinitions.ReadColumn(image, layout, row, 1);
            bool imported = (attributes & 0x2000) != 0;
            if ((attributes & 0x400) != 0 || (attributes & 0x2010) == 0x2000 ||
                (!allowVirtual && (attributes & 0x40) != 0) || (implementation & 7) != 0)
                return -2;
            bool debuggerQuery = imported && DebuggerNativeMetadata.IsAttachmentQuery(image, heaps, layout, row, implementation);
            int nativeImport = imported && !debuggerQuery ? Win32ModuleBinding.FindImport(image, heaps, layout, row, implementation, bundle, assembly) : 0;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            if (owner < 0) return -1;
            bool isStatic = (attributes & 0x10) != 0;
            // The initializer itself is reached only through its guard (decision 0057).
            if (isStatic && MethodNames.IsInitializer(image, layout, heaps, row) != initializer) return -2;
            var initializerFlags = new int[1];
            int initialization = TypeInitializers.Find(image, layout, heaps, owner, initializerFlags);
            if (initialization < 0) return initialization;
            if (context == CharacterSpan)
            {
                if (!CompactSpanStatics.IsDefinition(image, layout, heaps, owner, row)) return -2;
            }
            else if (context != 0)
            {
                // The closed layout must instantiate this method's own definition.
                if (ObjectLayouts.AssemblyOf(objects, context) != assembly || ObjectLayouts.TypeDef(objects, context) != owner)
                    return -1;
            }
            else
            {
                // An open generic body needs a closed declaring instantiation.
                int open = GenericParameters.Check(image, heaps, layout, owner, new int[0], objects, new int[8]);
                if (open != 0) return open < 0 ? open : -2;
            }
            // Compiler-owned representations can execute trusted managed bodies
            // without registering the desktop object's physical layout.
            int receiver = isStatic ? 0 : receiverOverride != 0 ? receiverOverride : context;
            if (!isStatic && receiver == 0 && PlatformTypeReferences.IsString(image, heaps, layout, owner << 2))
                receiver = String;
            if (!isStatic && receiver == 0 && allowVirtual && (attributes & 0x40) != 0 &&
                ObjectLayouts.IsCoreObjectType(image, heaps, layout, owner << 2))
                receiver = ObjectReference;
            if (!isStatic && receiver == 0)
            {
                receiver = BundleLayouts.Register(bundle, image, layout, heaps, assembly, owner, objects);
                // Constructors (decision 0042) and non-virtual instance methods
                // (decision 0049) take a value-type receiver. A method body that
                // writes through its receiver is diagnosed when it is compiled.
                if (receiver == -2 && (ObjectLayouts.IsConstructor(image, heaps, layout, row) || (attributes & 0x40) == 0))
                    receiver = BundleLayouts.RegisterValue(bundle, image, layout, heaps, assembly, owner, objects);
                if (receiver < 0) return receiver;
                if (ObjectLayouts.IsInterface(objects, receiver)) return -2;
            }
            if (!isStatic && initialization != 0 && initializerFlags[0] == 0 && ObjectLayouts.IsValueType(objects, receiver) &&
                !ObjectLayouts.IsConstructor(image, heaps, layout, row)) return -2;
            int signature = MethodDefinitions.ReadColumn(image, layout, row, 4);
            int arity = SignatureTypes.Read(bundle, image, heaps, signature, types, offset, receiver, layout, objects, assembly, context, methodArguments);
            if ((arity == 3 || arity == 4) && ScopedPathBinding.FindWrapper(image, layout, heaps, row) != 0)
                types[offset + 1] = ReadOnlyCharacterLocation;
            else if (arity > 0 && !imported)
            {
                ReadOnlyCharacterParameters.Apply(bundle, image, layout, heaps, assembly, row, types, offset, arity, objects);
                ReadOnlyCharacterParameters.ApplyBytes(bundle, image, layout, heaps, assembly, row, types, offset, arity, objects);
            }
            if ((debuggerQuery || nativeImport != 0) && arity >= 0 && (debuggerQuery ? arity != 0 || types[offset] != I32 :
                !Win32ModuleBinding.MatchesSignature(bundle, objects, nativeImport, types, offset, arity))) return -2;
            if (arity > 0 && !isStatic && ObjectLayouts.IsValueType(objects, receiver) &&
                ObjectLayouts.IsConstructor(image, heaps, layout, row))
            {
                // CLI: void .ctor(S& this, ...). Wasm: (S this, ...) -> S. The
                // receiver is the location's current aggregate on entry and the
                // constructed aggregate on return (decision 0042).
                if (types[offset] != Void) return -1;
                types[offset] = receiver;
            }
            return arity;
        }
    }
}
