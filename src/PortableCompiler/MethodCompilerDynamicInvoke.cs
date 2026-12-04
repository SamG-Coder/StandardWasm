using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // MethodCompiler, decision 0227 (lane A, Stage 810): `callvirt Delegate::DynamicInvoke(object[])` lowers to
    // DynamicInvokeDelegate before LinkOperands, which would otherwise pass a delegate list as CoreLib's Delegate class
    // receiver (StackDepths.DelegateAsClass, a located -2). The first call site binds the CoreLib constructors the
    // module's helper throws with (DelegateDynamicInvoke.WriteBody).
    internal static partial class MethodCompiler
    {
        private static int LowerDynamicInvokes(BundleImages bundle, MissingAssemblyStubs stubs, byte[] image, int[] layout,
            int[] heaps, int owner, int source, int[] records, int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices,
            int[] arities, int[] offsets, int[] signatures, int[] objects, int functions, int[] globals, byte[] literals,
            int[] literalSize, RuntimeReflectionPlan reflection)
        {
            DelegateDynamicInvoke.Plan plan = reflection.DynamicInvokes;
            for (int slot = 0; slot < records.Length; slot += BranchIl.Width)
            {
                // Decision 0229: CoreLib's callvirt Assembly::GetCustomAttributes(Type, bool) builds Attribute[] from metadata.
                bool definedCall = records[slot] == BranchIl.Call && records[slot + 3] != 0 &&
                    AssemblyAttributes.IsDefinedCall(image, layout, heaps, records[slot + 1]);
                if (definedCall || records[slot] == BranchIl.Call && records[slot + 3] != 0 &&
                    AssemblyAttributes.IsCall(image, layout, heaps, records[slot + 1]))
                {
                    AssemblyAttributes.Plan attributes = reflection.Attributes;
                    if (!attributes.Bound)
                    {
                        int status = reflection.Bind(bundle, globals, literals, literalSize);
                        if (status < 0) return status;
                        functions = AssemblyAttributes.Bind(bundle, owners, rows, contexts, bases, indices, arities, offsets,
                            signatures, objects, globals, literals, literalSize, functions, attributes);
                        if (functions < 0) return functions;
                    }
                    if (stubs != null && attributes.Check == 0)
                    {
                        attributes.Check = stubs.AddCheckTrap(bundle, owner, source, slot / BranchIl.Width, AssemblyAttributes.CheckMessage);
                        if (attributes.Check > 0)
                        {
                            attributes.TrapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, I32);
                            if (attributes.TrapGlobal < 0) return attributes.TrapGlobal;
                        }
                    }
                    records[slot] = definedCall ? BranchIl.AssemblyAttributeDefined : BranchIl.AssemblyAttributesCall;
                    records[slot + 1] = attributes.Vector;
                    records[slot + 3] = 0;
                    if (definedCall) continue;
                    // CoreLib's `castclass Attribute[]` after the call: the record already produces that exact vector (the CLR's
                    // attributeType[] seen through array covariance), so the cast is the identity.
                    int cast = records[slot + 2] * BranchIl.Width;
                    if (cast < records.Length && records[cast] == BranchIl.CastClass)
                    {
                        records[cast] = BranchIl.Nop;
                        records[cast + 1] = 0;
                        records[cast + 3] = 0;
                    }
                    continue;
                }
                // Decision 0228: the first Activator.CreateInstance(Type, bool, bool) call names the activation's check trap.
                if (records[slot] == BranchIl.Call && records[slot + 3] == 0 && stubs != null &&
                    reflection.DefaultActivations.Check == 0 && RuntimeDefaultActivation.IsCore(image, layout, heaps, records[slot + 1]))
                {
                    RuntimeDefaultActivation activation = reflection.DefaultActivations;
                    activation.Check = stubs.AddCheckTrap(bundle, owner, source, slot / BranchIl.Width, RuntimeDefaultActivation.CheckMessage);
                    if (activation.Check > 0)
                    {
                        activation.TrapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, I32);
                        if (activation.TrapGlobal < 0) return activation.TrapGlobal;
                    }
                    continue;
                }
                if (records[slot] != BranchIl.MemberCall || records[slot + 3] != 0x6f ||
                    !DelegateDynamicInvoke.IsMember(image, layout, heaps, records[slot + 1])) continue;
                if (!plan.Bound)
                {
                    functions = BindDynamicInvoke(bundle, owners, rows, contexts, bases, indices, arities, offsets, signatures,
                        objects, functions, literals, literalSize, plan);
                    if (functions < 0) return functions;
                }
                // A trapping build names this call site in the helper's traps (decision 0221); a strict build traps unnamed.
                int check = 0;
                if (stubs != null)
                {
                    check = stubs.AddCheckTrap(bundle, owner, source, slot / BranchIl.Width, DelegateDynamicInvoke.CheckMessage);
                    if (check > 0 && plan.TrapGlobal < 0)
                    {
                        plan.TrapGlobal = StaticFields.Register(globals, MissingAssemblyStubs.TrapOwner, 0, I32);
                        if (plan.TrapGlobal < 0) return plan.TrapGlobal;
                    }
                }
                records[slot] = BranchIl.DynamicInvokeDelegate;
                records[slot + 1] = plan.Vector;
                records[slot + 3] = check;
            }
            return functions;
        }

        // CoreLib's TargetInvocationException(Exception), TargetParameterCountException(string) with the CLR's message, the
        // fixed-tag exceptions' parameterless constructors and System.Reflection.Missing. Without CoreLib (or one of the
        // constructors) the helper traps where it would throw.
        private static int BindDynamicInvoke(BundleImages bundle, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions, byte[] literals,
            int[] literalSize, DelegateDynamicInvoke.Plan plan)
        {
            plan.Bound = true;
            plan.Vector = ObjectLayouts.RegisterArray(objects, ObjectLayouts.ObjectReference);
            if (plan.Vector < 0) return plan.Vector;
            for (int i = 0; i < plan.Fixed.Length; i += 2) plan.Fixed[i] = -1;
            var found = new int[2];
            if (InitializerFailures.FindCoreLib(bundle, found) < 0) return -1;
            if (found[0] < 0) return functions;
            int core = found[0];
            plan.CoreLib = core;
            byte[] coreLib = bundle.Get(core);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            plan.MissingRow = ObjectLayouts.FindTypeDefinition(coreLib, coreHeaps, coreLayout, "System.Reflection", "Missing");
            // instance void .ctor(class System.Exception)
            int wrap = FindConstructor(coreLib, coreHeaps, coreLayout, "TargetInvocationException", 0x12);
            if (wrap > 0)
            {
                functions = Bound(bundle, coreLib, coreLayout, coreHeaps, core, wrap, owners, rows, contexts, bases, indices, arities,
                    offsets, signatures, objects, functions, found);
                if (functions < 0) return functions;
                if (arities[found[0]] != 2) return -1;
                plan.WrapConstructor = found[0];
                plan.WrapClass = signatures[offsets[found[0]] + 1];
                plan.WrapException = signatures[offsets[found[0]] + 2];
            }
            // instance void .ctor(string): the CLR raises it with SR.Arg_ParmCnt, "Parameter count mismatch."
            int count = FindConstructor(coreLib, coreHeaps, coreLayout, "TargetParameterCountException", 0x0e);
            if (count > 0)
            {
                string message = DelegateDynamicInvoke.CountMessage;
                int start = literalSize[0];
                if (start + 2 * message.Length > literals.Length) return -3;
                for (int i = 0; i < message.Length; i++)
                {
                    literals[start + 2 * i] = (byte)message[i];
                    literals[start + 2 * i + 1] = (byte)(message[i] >> 8);
                }
                literalSize[0] = start + 2 * message.Length;
                functions = Bound(bundle, coreLib, coreLayout, coreHeaps, core, count, owners, rows, contexts, bases, indices, arities,
                    offsets, signatures, objects, functions, found);
                if (functions < 0) return functions;
                if (arities[found[0]] != 2) return -1;
                plan.CountConstructor = found[0];
                plan.CountClass = signatures[offsets[found[0]] + 1];
                plan.MessageStart = start;
                plan.MessageLength = message.Length;
            }
            return BindDefaultExceptions(bundle, core, owners, rows, contexts, bases, indices, arities, offsets, signatures, objects,
                functions, plan.Fixed);
        }

        // Decision 0228: the module's activation function (type, nonPublic, wrapExceptions) -> object, registered once, and
        // CoreLib's TargetInvocationException(Exception) for wrapExceptions.
        private static int BindDefaultActivation(BundleImages bundle, int[] owners, int[] rows, int[] contexts, int[] bases,
            int[] indices, int[] arities, int[] offsets, int[] signatures, int[] objects, int functions, RuntimeDefaultActivation activation)
        {
            if (activation.Function >= 0) return functions;
            if (functions >= owners.Length) return -3;
            int offset = NextSignature(offsets, arities, functions);
            if (offset + 3 >= signatures.Length) return -3;
            offsets[functions] = offset;
            arities[functions] = 3;
            signatures[offset] = ObjectLayouts.ObjectReference;
            signatures[offset + 1] = RuntimeTypeMetadata.Type;
            signatures[offset + 2] = Unsigned8;
            signatures[offset + 3] = Unsigned8;
            activation.Function = functions++;
            var found = new int[2];
            if (InitializerFailures.FindCoreLib(bundle, found) < 0) return -1;
            if (found[0] < 0) return functions;
            int core = found[0];
            byte[] coreLib = bundle.Get(core);
            var coreLayout = new int[4];
            var coreHeaps = new int[8];
            if (CompressedTables.FindWithHeaps(coreLib, coreLayout, coreHeaps) < 0) return -1;
            int wrap = FindConstructor(coreLib, coreHeaps, coreLayout, "TargetInvocationException", 0x12);
            if (wrap > 0)
            {
                functions = Bound(bundle, coreLib, coreLayout, coreHeaps, core, wrap, owners, rows, contexts, bases, indices, arities,
                    offsets, signatures, objects, functions, found);
                if (functions < 0) return functions;
                if (arities[found[0]] != 2) return -1;
                activation.WrapConstructor = found[0];
                activation.WrapClass = signatures[offsets[found[0]] + 1];
                activation.WrapException = signatures[offsets[found[0]] + 2];
            }
            // instance void System.MissingMethodException::.ctor(string), for the CLR's messages
            int missing = FindConstructor(coreLib, coreHeaps, coreLayout, "MissingMethodException", 0x0e, "System");
            if (missing > 0)
            {
                functions = Bound(bundle, coreLib, coreLayout, coreHeaps, core, missing, owners, rows, contexts, bases, indices,
                    arities, offsets, signatures, objects, functions, found);
                if (functions < 0) return functions;
                if (arities[found[0]] != 2) return -1;
                activation.MissingConstructor = found[0];
                activation.MissingClass = signatures[offsets[found[0]] + 1];
            }
            return functions;
        }

        // found[0] = the function index of CoreLib MethodDef `row`, registering it on first use.
        private static int Bound(BundleImages bundle, byte[] coreLib, int[] coreLayout, int[] coreHeaps, int core, int row,
            int[] owners, int[] rows, int[] contexts, int[] bases, int[] indices, int[] arities, int[] offsets, int[] signatures,
            int[] objects, int functions, int[] found)
        {
            int linked = indices[bases[core] + row] - 1;
            if (linked < 0)
            {
                functions = Register(bundle, coreLib, coreLayout, coreHeaps, core, row, 0, owners, rows, contexts, bases, indices,
                    arities, offsets, signatures, objects, functions);
                if (functions < 0) return functions;
                linked = functions - 1;
            }
            found[0] = linked;
            return functions;
        }

        // System.Reflection.<name>'s `instance void .ctor(T)` with one parameter whose element type is `element`, or 0.
        private static int FindConstructor(byte[] image, int[] heaps, int[] layout, string name, byte element,
            string space = "System.Reflection")
        {
            int type = ObjectLayouts.FindTypeDefinition(image, heaps, layout, space, name);
            if (type == 0) return 0;
            var range = new int[2];
            if (ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
            for (int method = range[0]; method < range[1]; method++)
            {
                if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), ".ctor")) continue;
                int blob = MethodDefinitions.ReadColumn(image, layout, method, 4);
                if (blob <= 0 || blob >= heaps[1]) continue;
                int at = heaps[0] + blob;
                if (image[at] >= 4 && image[at + 1] == 0x20 && image[at + 2] == 1 && image[at + 3] == 1 && image[at + 4] == element)
                    return method;
            }
            return 0;
        }
    }
}
