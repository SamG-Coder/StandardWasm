using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0227 (lane A, Stage 810, #232: SystemEvents.InvokeMarshaledCallbacks @0x5B,
    // SystemEventInvokeInfo.InvokeCallback @0xC, Control.InvokeMarshaledCallbackDo @0xEB): `callvirt
    // object Delegate::DynamicInvoke(object[])`.
    //
    // A delegate here is decision 0092's invocation list, not an instance of CoreLib's Delegate class, so CoreLib's
    // body (reflection over the Invoke method) cannot run. Every entry of a list records its nominal delegate type (0 for
    // EventHandler, a general key's ordinal + 1), so the call lowers to one record, DynamicInvokeDelegate:
    // [delegate, object[]] -> [object], which calls the module's one helper (written at module end, when every key is
    // known):
    //
    //   (list, args, check) -> object
    //   switch on entry 0's nominal type; for that type, as RuntimeMethodInfo.Invoke does for the Invoke method:
    //     args.Length (0 for null) != arity      -> throw new TargetParameterCountException("Parameter count mismatch.")
    //     each argument must be null or an instance of its parameter type, and never Type.Missing
    //     try { call every entry in order (decision 0092), keep the last result }
    //     catch (managed exception e)            -> throw new TargetInvocationException(e)
    //   return the result (null for void)
    //
    // The argument checks run before any entry is called and their exceptions are not wrapped, as on the CLR. The CLR
    // converts some arguments instead of rejecting them (primitive widening, enum <-> underlying, Type.Missing for a
    // parameter with a default) and raises ArgumentException naming both types otherwise. Those cases, a delegate type
    // with a parameter this helper cannot test (a value type, an interface, an array or a delegate) or a value-type
    // result, and an escaping exception that has no object to wrap (a fixed tag without a bound CoreLib constructor) are
    // not approximated: they trap, naming the call site's check trap in a trapping build (decision 0221).
    internal static class DelegateDynamicInvoke
    {
        // The module's DynamicInvoke plan, bound by the first call site (MethodCompiler.LowerDynamicInvokes).
        internal sealed class Plan
        {
            internal readonly int[] Fixups = new int[1]; // calls to the helper, resolved at module end
            internal bool Bound;
            internal int Vector;                         // object[]
            internal int WrapConstructor = -1, WrapClass, WrapException;
            internal int CountConstructor = -1, CountClass, MessageStart, MessageLength;
            internal int TrapGlobal = -1;
            internal int CoreLib = -1, MissingRow;
            // For each fixed failure i (TypeInitializerWasm's order): CoreLib's parameterless constructor and its class.
            internal readonly int[] Fixed = new int[2 * TypeInitializerWasm.FixedFailureCount];
        }

        internal const string CheckMessage =
            "Delegate.DynamicInvoke traps when the delegate type has a value-type, interface, array or delegate parameter or a " +
            "value-type result, when an argument is not an instance of its parameter type or is Type.Missing (the CLR converts or " +
            "rejects it with ArgumentException), or when the target raises an exception without an object to wrap in " +
            "TargetInvocationException";

        internal const string CountMessage = "Parameter count mismatch.";

        // instance object DynamicInvoke(object[])
        private static readonly byte[] Signature = { 0x20, 1, 0x1c, 0x1d, 0x1c };

        // Whether MemberRef `member` is System.Delegate::DynamicInvoke(object[]) of a platform assembly.
        internal static bool IsMember(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference) < 0 ||
                reference[AssemblyReferences.Depth] != 0 ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)reference[4], "DynamicInvoke") ||
                !SpanMetadata.IsPlatformType(image, layout, heaps, reference[AssemblyReferences.ParentType], "System", "Delegate"))
                return false;
            int blob = reference[5];
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, end, next);
            if (size != Signature.Length || size > end - next[0]) return false;
            for (int i = 0; i < size; i++)
                if (image[next[0] + i] != Signature[i]) return false;
            return true;
        }

        // A parameter the helper can test without converting: object, string, EventArgs (decision 0217) or a class layout.
        private static bool Testable(int[] objects, int type) =>
            type == ObjectReference || type == String || type == EventArgsReference ||
            type >= FirstClass && type - FirstClass < objects[0] && !IsValueType(objects, type) && !IsInterface(objects, type) &&
            ArrayElement(objects, type) == 0;

        private static bool Supported(int[] objects, int key)
        {
            int count = DelegateShapes.InvokeParameterCount(objects, key), result = DelegateShapes.InvokeResult(objects, key);
            if (count < 0) return false;
            for (int i = 0; i < count; i++)
                if (!Testable(objects, DelegateShapes.InvokeParameter(objects, key, i))) return false;
            return result == Void || IsReference(result) && !IsValueType(objects, result);
        }

        // The helper's body. Parameters: 0 list, 1 args, 2 check (the call site's trap ordinal, 0 when not trapping).
        internal static int WriteBody(byte[] code, int used, int[] objects, Plan plan, int[] typeFixups, int hostImports)
        {
            int maximum = 2; // EventHandler's
            for (int ordinal = 0; ordinal < DelegateShapes.EntryCount(objects); ordinal++)
            {
                int key = DelegateShapes.KeyAt(ordinal);
                if (Supported(objects, key) && DelegateShapes.InvokeParameterCount(objects, key) > maximum)
                    maximum = DelegateShapes.InvokeParameterCount(objects, key);
            }
            if (code.Length - used < 1024 + 160 * maximum * (DelegateShapes.EntryCount(objects) + 1)) return -3;
            const int count = 3, nominal = 4, result = 8, first = 10; // then index 5, length 6, entry 7, caught 9 (Arm)
            code[used++] = 3; // local groups
            code[used++] = 4; code[used++] = 0x7f; // count, nominal, index, length
            code[used++] = 1; code[used++] = 0x63; code[used++] = WasmBinary.EventEntryHeap; // entry
            used = WasmBinary.Unsigned(code, used, 2 + maximum); code[used++] = 0x6d; // result, caught, arguments
            // count = args == null ? 0 : args.Length
            used = Local(code, used, 0x20, 1);
            code[used++] = 0xd1; // ref.is_null
            code[used++] = 0x04; code[used++] = 0x7f;
            used = Const(code, used, 0);
            code[used++] = 0x05;
            used = Local(code, used, 0x20, 1);
            code[used++] = 0xfb; code[used++] = 15; // array.len
            code[used++] = 0x0b;
            used = Local(code, used, 0x21, count);
            // nominal = list[0].delegateType: a list is never empty (decision 0092)
            used = Local(code, used, 0x20, 0);
            used = Const(code, used, 0);
            code[used++] = 0xfb; code[used++] = 0x0b; code[used++] = WasmBinary.EventHandlerHeap; // array.get
            code[used++] = 0xfb; code[used++] = 0x02; code[used++] = WasmBinary.EventEntryHeap; code[used++] = EventWasm.EntryDelegateType;
            used = Local(code, used, 0x21, nominal);
            code[used++] = 0x02; code[used++] = 0x40; // block $done
            used = Arm(code, used, objects, plan, typeFixups, hostImports, 0, 0, first);
            for (int ordinal = 0; ordinal < DelegateShapes.EntryCount(objects); ordinal++)
                used = Arm(code, used, objects, plan, typeFixups, hostImports, ordinal + 1, DelegateShapes.KeyAt(ordinal), first);
            used = Trap(code, used, plan); // no arm: a nominal type this module never constructs
            code[used++] = 0x0b; // end $done
            used = Local(code, used, 0x20, result);
            code[used++] = 0x0b;
            return used;
        }

        // `if (nominal == value) { ...; br $done }`. key 0 is EventHandler.
        private static int Arm(byte[] code, int used, int[] objects, Plan plan, int[] typeFixups, int hostImports, int value,
            int key, int first)
        {
            const int count = 3, nominal = 4, index = 5, length = 6, entry = 7, result = 8, caught = 9;
            used = Local(code, used, 0x20, nominal);
            used = Const(code, used, value);
            code[used++] = 0x46; // i32.eq
            code[used++] = 0x04; code[used++] = 0x40;
            if (key != 0 && !Supported(objects, key))
            {
                used = Trap(code, used, plan);
                code[used++] = 0x0b;
                return used;
            }
            int arity = key == 0 ? 2 : DelegateShapes.InvokeParameterCount(objects, key);
            int returned = key == 0 ? Void : DelegateShapes.InvokeResult(objects, key);
            // The argument count, before any argument is read.
            used = Local(code, used, 0x20, count);
            used = Const(code, used, arity);
            code[used++] = 0x47; // i32.ne
            code[used++] = 0x04; code[used++] = 0x40;
            if (plan.CountConstructor < 0) used = Trap(code, used, plan);
            else
            {
                // throw new TargetParameterCountException("Parameter count mismatch.")
                used = NewException(code, used, plan.CountClass, caught);
                used = Const(code, used, plan.MessageStart);
                used = Const(code, used, plan.MessageLength);
                code[used++] = 0xfb; code[used++] = 9; code[used++] = 4; code[used++] = 0; // array.new_data Char[]
                used = StringWasm.Wrap(code, used);
                code[used++] = 0x10;
                used = WasmBinary.Unsigned(code, used, hostImports + plan.CountConstructor);
                used = Local(code, used, 0x20, caught);
                used = ExceptionTagsWasm.Throw(code, used, ExceptionTagsWasm.ObjectTag);
            }
            code[used++] = 0x0b;
            // Each argument: null, or an instance of its parameter type; never Type.Missing.
            int missing = plan.CoreLib >= 0 && plan.MissingRow > 0 ? Find(objects, plan.CoreLib, plan.MissingRow, new int[0]) : 0;
            int eventArgs = EventArgsClass(objects);
            for (int i = 0; i < arity; i++)
            {
                int parameter = key == 0 ? (i == 0 ? ObjectReference : EventArgsReference) : DelegateShapes.InvokeParameter(objects, key, i);
                used = Local(code, used, 0x20, 1);
                used = Const(code, used, i);
                used = Gc(code, used, 0x0b, plan.Vector); // array.get
                used = Local(code, used, 0x21, first + i);
                if (parameter != ObjectReference)
                {
                    used = Local(code, used, 0x20, first + i);
                    code[used++] = 0xfb; code[used++] = 21; // ref.test (ref null P): null passes
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(parameter));
                    if (parameter == EventArgsReference && eventArgs != 0)
                    {
                        used = Local(code, used, 0x20, first + i);
                        code[used++] = 0xfb; code[used++] = 20; // ref.test (ref EventArgs class): every subclass
                        used = WasmBinary.Signed(code, used, WasmBinary.HeapType(eventArgs));
                        code[used++] = 0x72; // i32.or
                    }
                    code[used++] = 0x45; // i32.eqz
                    code[used++] = 0x04; code[used++] = 0x40;
                    used = Trap(code, used, plan);
                    code[used++] = 0x0b;
                }
                if (missing != 0)
                {
                    used = Local(code, used, 0x20, first + i);
                    code[used++] = 0xfb; code[used++] = 20; // ref.test (ref Missing)
                    used = WasmBinary.Signed(code, used, WasmBinary.HeapType(missing));
                    code[used++] = 0x04; code[used++] = 0x40;
                    used = Trap(code, used, plan);
                    code[used++] = 0x0b;
                }
            }
            // block $ok; block $other; block $wrap (result eqref); block $fixed[k-1] .. $fixed[0]
            //   try_table (catch fixed_i -> i) (catch $object -> k) (catch_all -> k + 1)
            int bound = 0;
            for (int i = 0; i < TypeInitializerWasm.FixedFailureCount; i++) if (plan.Fixed[2 * i] >= 0) bound++;
            code[used++] = 0x02; code[used++] = 0x40; // $ok
            code[used++] = 0x02; code[used++] = 0x40; // $other
            code[used++] = 0x02; code[used++] = 0x6d; // $wrap
            for (int i = 0; i < bound; i++) { code[used++] = 0x02; code[used++] = 0x40; }
            code[used++] = 0x1f; code[used++] = 0x40; // try_table
            used = WasmBinary.Unsigned(code, used, bound + 2);
            int label = 0;
            for (int i = 0; i < TypeInitializerWasm.FixedFailureCount; i++)
            {
                if (plan.Fixed[2 * i] < 0) continue;
                code[used++] = 0x00;
                code[used++] = (byte)TypeInitializerWasm.FixedFailureTag(i);
                used = WasmBinary.Unsigned(code, used, label++);
            }
            code[used++] = 0x00; code[used++] = ExceptionTagsWasm.ObjectTag;
            used = WasmBinary.Unsigned(code, used, bound);
            code[used++] = 0x02; // catch_all
            used = WasmBinary.Unsigned(code, used, bound + 1);
            // Every entry in order, keeping the last result (decision 0092).
            used = Local(code, used, 0x20, 0);
            code[used++] = 0xfb; code[used++] = 15; // array.len
            used = Local(code, used, 0x21, length);
            used = Const(code, used, 0);
            used = Local(code, used, 0x21, index);
            code[used++] = 0x02; code[used++] = 0x40;
            code[used++] = 0x03; code[used++] = 0x40;
            used = Local(code, used, 0x20, index);
            used = Local(code, used, 0x20, length);
            code[used++] = 0x4f; // i32.ge_u
            code[used++] = 0x0d; code[used++] = 1;
            used = Local(code, used, 0x20, 0);
            used = Local(code, used, 0x20, index);
            code[used++] = 0xfb; code[used++] = 0x0b; code[used++] = WasmBinary.EventHandlerHeap;
            used = Local(code, used, 0x21, entry);
            used = Local(code, used, 0x20, entry);
            code[used++] = 0xfb; code[used++] = 0x02; code[used++] = WasmBinary.EventEntryHeap; code[used++] = EventWasm.EntryTarget;
            // Reference parameters travel as eqref in every thunk (GeneralDelegates.ThunkStorage, EventThunkType).
            for (int i = 0; i < arity; i++) used = Local(code, used, 0x20, first + i);
            used = Local(code, used, 0x20, entry);
            code[used++] = 0xfb; code[used++] = 0x02; code[used++] = WasmBinary.EventEntryHeap; code[used++] = EventWasm.EntryMethod;
            code[used++] = 0xfb; code[used++] = 0x16; // ref.cast (ref thunk)
            if (key == 0) code[used++] = WasmBinary.EventThunkType;
            else used = WasmIndexFixups.WriteAt(code, used, 0, typeFixups, key - DelegateShapes.KeyBase);
            code[used++] = 0x14; // call_ref thunk
            if (key == 0) code[used++] = WasmBinary.EventThunkType;
            else used = WasmIndexFixups.WriteAt(code, used, 0, typeFixups, key - DelegateShapes.KeyBase);
            if (returned != Void) used = Local(code, used, 0x21, result);
            used = Local(code, used, 0x20, index);
            used = Const(code, used, 1);
            code[used++] = 0x6a;
            used = Local(code, used, 0x21, index);
            code[used++] = 0x0c; code[used++] = 0;
            code[used++] = 0x0b; // end loop
            code[used++] = 0x0b; // end block
            if (returned == Void)
            {
                code[used++] = 0xd0; code[used++] = StackSpillWasm.NullRef; // ref.null none
                used = Local(code, used, 0x21, result);
            }
            code[used++] = 0x0c; // br $ok
            used = WasmBinary.Unsigned(code, used, bound + 3);
            code[used++] = 0x0b; // end try_table
            code[used++] = 0x00; // the try body always branches
            // A bound fixed tag carries no object: build CoreLib's (parameterless constructor) and wrap it.
            int built = 0;
            for (int i = 0; i < TypeInitializerWasm.FixedFailureCount; i++)
            {
                if (plan.Fixed[2 * i] < 0) continue;
                code[used++] = 0x0b; // end $fixed[built]
                used = NewException(code, used, plan.Fixed[2 * i + 1], caught);
                code[used++] = 0x10;
                used = WasmBinary.Unsigned(code, used, hostImports + plan.Fixed[2 * i]);
                used = Local(code, used, 0x20, caught);
                code[used++] = 0x0c; // br $wrap with the eqref
                used = WasmBinary.Unsigned(code, used, bound - 1 - built);
                built++;
            }
            code[used++] = 0x0b; // end $wrap: the escaping managed exception object
            used = Local(code, used, 0x21, caught);
            if (plan.WrapConstructor < 0) used = Trap(code, used, plan);
            else
            {
                // throw new TargetInvocationException((Exception)caught)
                used = NewException(code, used, plan.WrapClass, result);
                used = Local(code, used, 0x20, caught);
                code[used++] = 0xfb; code[used++] = 0x17; // ref.cast (ref null Exception)
                used = WasmBinary.Signed(code, used, WasmBinary.HeapType(plan.WrapException));
                code[used++] = 0x10;
                used = WasmBinary.Unsigned(code, used, hostImports + plan.WrapConstructor);
                used = Local(code, used, 0x20, result);
                used = ExceptionTagsWasm.Throw(code, used, ExceptionTagsWasm.ObjectTag);
            }
            code[used++] = 0x0b; // end $other: an exception without an object to wrap
            used = Trap(code, used, plan);
            code[used++] = 0x0b; // end $ok
            code[used++] = 0x0c; code[used++] = 1; // br $done
            code[used++] = 0x0b; // end if
            return used;
        }

        // [] -> [(ref null class)] for the constructor call; `scratch` keeps the new object as eqref.
        private static int NewException(byte[] code, int used, int type, int scratch)
        {
            int heap = WasmBinary.HeapType(type);
            code[used++] = 0xfb; code[used++] = 1; // struct.new_default
            used = WasmBinary.Unsigned(code, used, heap);
            used = Local(code, used, 0x22, scratch);
            code[used++] = 0xfb; code[used++] = 0x17; // ref.cast (ref null class)
            return WasmBinary.Signed(code, used, heap);
        }

        // Names the call site's check trap (a trapping build), then traps: never a guessed answer.
        private static int Trap(byte[] code, int used, Plan plan)
        {
            if (plan.TrapGlobal >= 0)
            {
                used = Local(code, used, 0x20, 2);
                code[used++] = 0x24; // global.set "\0trapMethod"
                used = WasmBinary.Unsigned(code, used, plan.TrapGlobal);
            }
            code[used++] = 0x00;
            return used;
        }
    }
}
