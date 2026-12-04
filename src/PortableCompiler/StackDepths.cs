using static PortableCompiler.BranchIl;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class StackDepths
    {
        internal static int Analyze(int[] records, int[] depths, int[] states, int maximum,
            int[] frame, int result, int[] signatures, int[] offsets, int[] arities, int[] location, int[] catchRegion,
            byte[] outgoingNulls, int[] outgoingReferences, int[] objects, int[] virtualTypes, byte[] allocatedStates, int[] descriptorMismatch, int[] contexts)
        {
            if (depths.Length == 0)
                return -1;
            var pending = new int[depths.Length];
            var stack = new int[maximum];
            // The proof is separate from the declared stack type. Only methods
            // with deferred virtual calls need an allocation bit per slot.
            var allocated = new byte[allocatedStates.Length == 0 ? 0 : maximum];
            depths[0] = 1;
            // Link pending offsets through their own entries. A refined join can
            // enqueue a processed instruction again, with at most one entry per offset.
            pending[0] = 1;
            int head = 1;
            if (catchRegion.Length != 0)
            {
                for (int clause = 0; clause < catchRegion.Length; clause += ExceptionClauses.Width)
                {
                    int handler = catchRegion[clause + ExceptionClauses.Resume];
                    if (depths[handler] != 0) continue;
                    if (ExceptionClauses.IsBound(catchRegion, clause))
                    {
                        // [caught]: the clause's class, or Object for a catch of System.Object.
                        // MethodCompiler only accepts a bound clause that receives objects.
                        int mask = catchRegion[clause + ExceptionClauses.Mask];
                        if (maximum == 0 || !ManagedExceptionClauses.CatchesObjects(mask)) return -2;
                        depths[handler] = 2;
                        states[handler * maximum] = ManagedExceptionClauses.CaughtClass(mask);
                    }
                    else depths[handler] = 1; // Handler resumes after discarding the exception.
                    pending[handler] = head + 1;
                    head = handler + 1;
                }
            }
            while (head != 0)
            {
                int pc = head - 1;
                head = pending[pc] - 1;
                pending[pc] = 0;
                if (location.Length != 0) location[2] = pc;
                int slot = pc * BranchIl.Width;
                int kind = records[slot];
                // FieldValueCell types as ldfld, then its value becomes the cell's location (see BranchIl).
                bool fieldCell = kind == FieldValueCell;
                if (fieldCell) kind = GetField;
                int depth = depths[pc] - 1;
                if (depth != 0 && ExceptionClauses.StartsTry(catchRegion, pc)) return -1;
                int operand = records[slot + 1];
                for (int i = 0; i < depth; i++)
                {
                    int index = pc * maximum + i;
                    stack[i] = states[index];
                    if (allocated.Length != 0) allocated[i] = allocatedStates[index];
                }
                if (kind == Return)
                {
                    if (depth == 1 && stack[0] == ReadOnlyCharacterLocation) return -2;
                    // Decision 0110: a demanded descriptor result read from a Type-class slot.
                    if (result == PeLibrary.RuntimeTypeMetadata.Type && depth == 1 &&
                        PeLibrary.ObjectLayouts.DescriptorKind(objects, stack[0]) == PeLibrary.RuntimeTypeMetadata.Type)
                    {
                        descriptorMismatch[RuntimeTypeCalls.RefusedResult] = 1;
                        return -2;
                    }
                    // #401: a native address returned as a managed byref (`ref *p`, as CoreLib's
                    // Overlapped.GCHandleRef does) is valid unverifiable IL: unsupported, not malformed.
                    if (result != Void && depth == 1 && !Assignable(stack[0], result, objects) &&
                        PointerByrefMix(stack[0], result)) return -2;
                    // Swarm G4 (#232): a boxed value (`box` erases it to Object on this stack) returned as an interface
                    // it implements, as SortedList<TKey,TValue>.GetEnumerator returns its boxed struct enumerator
                    // (System.Collections 495 IL 0x0C). Valid IL; interface dispatch on a boxed struct is not represented
                    // yet (Stage 755 for arguments), so it is unsupported, not malformed. A type descriptor returned as
                    // the System.Type class, or the converse (decision 0110), is the same.
                    if (result != Void && depth == 1 && !Assignable(stack[0], result, objects) &&
                        (BoxedAsInterface(stack[0], result, objects) || DescriptorAsClass(stack[0], result, objects) ||
                        ClassAsDescriptor(stack[0], result, objects))) return -2;
                    if (result == Void ? depth != 0 : depth != 1 || !Assignable(stack[0], result, objects))
                        return -1;
                    continue;
                }

                if (kind == ThrowNull)
                {
                    if (depth == 0) return -1;
                    // The null literal raises NullReferenceException. A managed class reference
                    // travels on the object tag after a null test (decision 0054). Interfaces
                    // and value types keep the explicit diagnostic.
                    int thrown = stack[depth - 1];
                    if (thrown != NullValue && (thrown < FirstClass || IsInterface(objects, thrown) ||
                        IsValueType(objects, thrown))) return -2;
                    continue; // throw has no normal successor and clears the evaluation stack.
                }
                if (kind == ThrowFrameworkArgument)
                {
                    // A lowered `newobj <platform exception>; throw` leaves the constructor's
                    // arguments, which the throw discards (decision 0104).
                    if ((records[slot + 3] & PlatformExceptionThrows.DiscardsArguments) == 0 && !Match(stack, depth, I32)) return -1;
                    continue;
                }
                if (kind == Rethrow || kind == EndFinally) continue; // Unwinding drops the evaluation stack.

                bool fieldStore = kind == SetField || kind == UpdateConstructorField;
                int next;
                if (kind == Leave)
                {
                    if (catchRegion.Length == 0) return -2;
                    next = 0; // leave clears the CIL evaluation stack.
                }
                else if (kind == StaticReference || kind == StaticValue)
                {
                    int type = records[slot + Width + 1], action = records[slot + 3];
                    if (action == StaticReferenceWasm.Write)
                        next = depth > 0 && Assignable(stack[depth - 1], type, objects) ? depth - 1 : -2;
                    else
                        next = Push(stack, allocated, depth,
                            action == StaticReferenceWasm.Address ? LocationFromIdentity(objects, type) : type);
                }
                else if (kind == ExchangeHandlerField)
                {
                    // The field's storage: EventHandler or a general delegate key (Stage 221).
                    int exchanged = FieldAccess.Storage(records[slot + 3]);
                    if ((depth == 0 || !Assignable(stack[depth - 1], FieldAccess.Owner(records[slot + 3]), objects)) ||
                        frame[records[slot + BranchIl.Width + 1]] != exchanged ||
                        frame[records[slot + 2 * BranchIl.Width + 1]] != exchanged)
                        return -1;
                    next = Push(stack, allocated, depth - 1, exchanged);
                }
                else if ((kind == GetField || fieldStore || kind == FieldAddress || kind == TakeProjectedFieldAddress) &&
                    records.Length > slot + 2 * BranchIl.Width + 3 && records[slot + 2 * BranchIl.Width + 2] != 0 &&
                    depth >= (fieldStore ? 2 : 1) && IsNativeInteger(stack[depth - (fieldStore ? 2 : 1)]))
                {
                    // Stage 143 (decision 0071): p->F through an S* address in memory 0.
                    int storage = FieldAccess.Storage(records[slot + 3]);
                    // A proven native layout exposes pointer fields as real
                    // addresses, including a void** vtable field.
                    bool pointerField = records[slot + 2 * BranchIl.Width + 3] == 0x4d;
                    // #356: load kind 0 is a nested struct without a native aggregate plan. A one-word
                    // access would silently drop its fields, so it stays a located diagnostic.
                    if ((kind == GetField || fieldStore) && records[slot + 2 * BranchIl.Width + 3] == 0) next = -2;
                    else if (kind == GetField) next = Push(stack, allocated, depth - 1, pointerField ? Native : StackType(storage));
                    else if (kind == FieldAddress || kind == TakeProjectedFieldAddress) next = Push(stack, allocated, depth - 1, Native);
                    else next = Assignable(stack[depth - 1], storage, objects) || pointerField && IsNativeInteger(stack[depth - 1])
                        ? depth - 2 : -2;
                }
                else if (kind == VirtualCall)
                {
                    int arity = records[slot + 3];
                    int operation = records[slot + Width + 2];
                    if ((operation == RuntimeTypeAssignableFrom || operation == RuntimeTypeSubclassOf) && depth >= 2 &&
                        (RuntimeTypeGenericKind.IsDescriptorReceiver(stack[depth - 2]) ||
                            MethodCompiler.TypeClassDescriptor(objects, stack[depth - 2], operation)) &&
                        RelationArgument(objects, stack[depth - 1], operation))
                        next = Push(stack, allocated, depth - 2, I32);
                    else if ((operation == RuntimeTypeIsGeneric || operation == RuntimeTypeGenericDefinition || operation == RuntimeTypeEnumUnderlying ||
                        operation == RuntimeTypeGenericArguments || operation == RuntimeTypeIsEnum || operation == RuntimeTypeIsValue || operation == RuntimeTypeIsInterface ||
                        operation == RuntimeTypeIsGenericDefinition || operation == RuntimeTypeCode ||
                        operation == RuntimeTypeMemberType) && depth >= 1 &&
                        (RuntimeTypeGenericKind.IsDescriptorReceiver(stack[depth - 1]) ||
                            MethodCompiler.TypeClassDescriptor(objects, stack[depth - 1], operation) ||
                            operation == RuntimeTypeCode && stack[depth - 1] == NullValue))
                        next = Push(stack, allocated, depth - 1,
                            operation == RuntimeTypeIsGeneric || operation == RuntimeTypeIsEnum || operation == RuntimeTypeIsValue || operation == RuntimeTypeIsInterface ||
                            operation == RuntimeTypeIsGenericDefinition || operation == RuntimeTypeCode ||
                            operation == RuntimeTypeMemberType ? I32 : operation == RuntimeTypeGenericDefinition || operation == RuntimeTypeEnumUnderlying ? PeLibrary.RuntimeTypeMetadata.Type :
                                records[slot + 2 * Width + 1]);
                    else if (operation == AssemblyDescriptorSlot && depth >= arity &&
                        stack[depth - arity] == PeLibrary.RuntimeTypeMetadata.Assembly)
                    {
                        // Swarm G4 (#232): the RuntimeAssembly descriptor as the receiver of a CoreLib Assembly virtual;
                        // LinkVirtualCalls binds the sealed RuntimeAssembly's own body. The other arguments verify as usual.
                        int held = stack[depth - arity];
                        stack[depth - arity] = virtualTypes[operand + 1];
                        next = CallShape(stack, allocated, depth, virtualTypes, operand, arity, 0, objects);
                        if (next < 0) stack[depth - arity] = held;
                    }
                    else if (operation == PeLibrary.MonoAssemblyNameMetadata.GetNameSlot && depth >= arity &&
                        stack[depth - arity] == PeLibrary.RuntimeTypeMetadata.Assembly)
                        next = arity == 1 || arity == 2 && Assignable(stack[depth - 1], I32, objects)
                            ? Push(stack, allocated, depth - arity, virtualTypes[operand]) : -1;
                    else next = CallShape(stack, allocated, depth, virtualTypes, operand, arity, 0, objects);
                    // An unlowered reflection member is valid IL, but a
                    // compiler descriptor cannot be sent to an upstream body.
                    if (next < 0 && depth >= arity && PeLibrary.RuntimeTypeMetadata.IsReference(stack[depth - arity]))
                        return -2;
                    if (next < 0 && depth >= arity)
                    {
                        for (int argument = 1; argument < arity; argument++)
                        {
                            if (stack[depth - arity + argument] != PeLibrary.RuntimeTypeMetadata.Type ||
                                virtualTypes[operand + 1 + argument] < FirstClass) continue;
                            descriptorMismatch[1] = argument;
                            descriptorMismatch[3] = slot + 1;
                            break;
                        }
                    }
                }
                else if (kind == ReadReflection)
                {
                    bool typeText = PeLibrary.ReflectionMembers.IsTypeText(operand);
                    int receiver = operand == PeLibrary.ReflectionMembers.TypeModule ||
                        operand == PeLibrary.ReflectionMembers.TypeAssembly ||
                        typeText ? PeLibrary.RuntimeTypeMetadata.Type : PeLibrary.RuntimeTypeMetadata.Module;
                    int resultType = operand == PeLibrary.ReflectionMembers.TypeModule ? PeLibrary.RuntimeTypeMetadata.Module :
                        operand == PeLibrary.ReflectionMembers.ModuleName ||
                        typeText ? String : PeLibrary.RuntimeTypeMetadata.Assembly;
                    // Decision 0110: a Type-class receiver holds a descriptor or null unless the
                    // program allocates a Type subclass, which the linker checks at the end.
                    if (depth == 0 || !Assignable(stack[depth - 1], receiver, objects) &&
                        !(PeLibrary.ObjectLayouts.DescriptorKind(objects, stack[depth - 1]) == receiver &&
                            PeLibrary.ObjectLayouts.IsDescriptorReference(objects, stack[depth - 1]))) return -2;
                    next = Push(stack, allocated, depth - 1, resultType);
                }
                else if (kind == Call && records[slot + 3] == 0 &&
                    NativeReceiverCalls.UsesNativeReceiver(contexts[operand], stack, depth - arities[operand]))
                {
                    // Check the unchanged call shape. Binding uses the original
                    // receiver stored in states to select a native body.
                    stack[depth - arities[operand]] = signatures[offsets[operand] + 1];
                    next = CallShape(stack, allocated, depth, signatures, offsets[operand], arities[operand], 0, objects);
                }
                else if (kind == JoinPinnedValue) next = depth;
                else
                {
                    // Stage 814: a call's joined struct pins (JoinPinnedValue) pass their value cells as native
                    // addresses too; the call's own pinned argument is checked by Transition.
                    next = kind == CallPinnedValueNative ? JoinedArguments(records, slot, stack, depth, arities[operand]) : 0;
                    if (next >= 0) next = Transition(stack, allocated, depth, kind, operand, records[slot + 3], frame,
                        signatures, offsets, arities, objects);
                }
                if (fieldCell && next > 0)
                {
                    int cellLocation = FieldCellLocation(FieldAccess.Storage(records[slot + 3]));
                    if (cellLocation == 0) return -2;
                    stack[next - 1] = cellLocation;
                }
                if (next < 0)
                {
                    int field = records[slot + 3];
                    // CoreLib's own String fields (`stfld String::_firstChar` after FastAllocateString in
                    // String.CreateFromChar) are valid IL on a string receiver. System.String is not a class
                    // layout, so an access that no string lowering claimed is unsupported (-2), not malformed.
                    // Writable _firstChar support itself is #502 (lane B).
                    int fieldReceiver = kind == SetField ? depth - 2 : depth - 1;
                    if ((kind == GetField || kind == SetField || kind == FieldAddress) && fieldReceiver >= 0 &&
                        stack[fieldReceiver] == String) return -2;
                    if (depth > 0 && stack[depth - 1] == PeLibrary.RuntimeTypeMetadata.Type &&
                        FieldAccess.Storage(field) >= FirstClass &&
                        (kind == UpdateValue || kind == UpdateConstructorField ||
                            kind == SetField && depth >= 2 &&
                            Assignable(stack[depth - 2], FieldAccess.Owner(field), objects)))
                        descriptorMismatch[4] = slot + 1;
                    if (kind == EqualRuntimeDescriptors && operand == PeLibrary.RuntimeTypeMetadata.Type && depth >= 2)
                    {
                        for (int index = depth - 1; index >= depth - 2; index--)
                        {
                            if (stack[index] < FirstClass) continue;
                            int source = RuntimeTypeReturnDemand.Find(records, pc, index, depths, arities, frame,
                                catchRegion, stack[index], signatures, offsets);
                            if (source < -1)
                            {
                                descriptorMismatch[5] = -source - 1;
                                break;
                            }
                            if (source < 0) continue;
                            descriptorMismatch[2] = source + 1;
                            break;
                        }
                    }
                    if (kind == Store && depth > 0 && frame[operand] == CharacterLocation &&
                        stack[depth - 1] == ReadOnlyCharacterLocation)
                        descriptorMismatch[ReadOnlyCharacterCalls.Local] = operand + 1;
                    if (kind == Call || kind == NewObject)
                    {
                        int first = kind == NewObject ? 1 : 0;
                        int count = arities[operand], start = depth - count;
                        if (start + first >= 0)
                        {
                            for (int i = first; i < count; i++)
                            {
                                int expected = signatures[offsets[operand] + 1 + i];
                                if (kind == Call && records[slot + 3] == 0 && expected == CharacterLocation &&
                                    stack[start + i] == ReadOnlyCharacterLocation)
                                {
                                    descriptorMismatch[ReadOnlyCharacterCalls.Target] = operand + 1;
                                    descriptorMismatch[ReadOnlyCharacterCalls.Argument] = i;
                                    break;
                                }
                                if (expected == PeLibrary.RuntimeTypeMetadata.Type &&
                                    PeLibrary.ObjectLayouts.DescriptorKind(objects, stack[start + i]) == PeLibrary.RuntimeTypeMetadata.Type)
                                {
                                    // Decision 0110: a Type-class argument for a descriptor parameter.
                                    descriptorMismatch[RuntimeTypeCalls.RefusedTarget] = operand + 1;
                                    descriptorMismatch[RuntimeTypeCalls.RefusedArgument] = i;
                                    next = -2;
                                    break;
                                }
                                if (stack[start + i] == PeLibrary.RuntimeTypeMetadata.Type && expected >= FirstClass)
                                {
                                    descriptorMismatch[0] = operand + 1;
                                    descriptorMismatch[1] = i;
                                    break;
                                }
                            }
                        }
                    }
                    return next;
                }
                if (outgoingNulls.Length != 0)
                    for (int i = 0; i < next; i++)
                        outgoingNulls[pc * maximum + i] = stack[i] == NullValue ? (byte)1 :
                            stack[i] == NativeZero ? (byte)2 : (byte)0;
                if (outgoingReferences.Length != 0)
                    for (int i = 0; i < next; i++)
                        outgoingReferences[pc * maximum + i] = IsReference(stack[i]) ? stack[i] : 0;
                if (kind == Branch || kind == Conditional || kind == Leave)
                {
                    head = Edge(operand, next, maximum, stack, depths, states, pending, head, objects, allocated, allocatedStates);
                    if (head < 0) return -1;
                }
                if (kind == Switch)
                {
                    int count = records[slot + 3];
                    for (int i = 0; i < count; i++)
                    {
                        head = Edge(SwitchTarget(records, operand, i), next, maximum, stack, depths, states, pending, head, objects, allocated, allocatedStates);
                        if (head < 0) return -1;
                    }
                }
                if (kind != Branch && kind != Leave)
                {
                    head = Edge(records[slot + 2], next, maximum, stack, depths, states, pending, head, objects, allocated, allocatedStates);
                    if (head < 0) return -1;
                }
            }
            return 0;
        }

        private static int CallShape(int[] stack, byte[] allocated, int depth, int[] types, int offset, int arity,
            int constructed, int[] objects)
        {
            int start = depth - arity + constructed;
            if (start < 0) return -1;
            for (int i = constructed; i < arity; i++)
            {
                int argument = stack[start + i - constructed];
                // #273 (lane B) and #401: an unmanaged pointer passed where a managed byref is expected
                // is valid but unverifiable IL, as in CoreLib's Number.WriteTwoDigits passing its
                // TChar* to Unsafe.CopyBlockUnaligned(ref byte, ...). A native address cannot become a
                // managed location here, so it is unsupported, not malformed. PointerByrefMix also
                // covers a byref to a pointer parameter and a byref of another element type.
                int parameter = types[offset + 1 + i];
                if (DescriptorAsClass(argument, parameter, objects)) return -2;
                // #232 (G1b, Stage 678): an unmanaged pointer passed as a writable `ref byte` (Utf8Utility.TranscodeToUtf8's
                // byte* output into its writers, Ascii.NarrowUtf16ToAscii's `pAsciiBuffer + i`). The call passes the byte
                // location with a null owner, which is that native address (NativeByteArguments).
                // The same for a `ref int` (#232 G1b: Control.WmWindowPosChanging passes `&pos->x` of a native WINDOWPOS*).
                if (IsNativeInteger(argument) && (parameter == WritableByteLocation || parameter == Int32Location)) continue;
                if (!Assignable(argument, parameter, objects))
                    return argument == ReadOnlyCharacterLocation || PointerByrefMix(argument, parameter) ||
                        ArrayAsReference(argument, parameter, objects) || ConstructorReceiver(argument, parameter) ||
                        PointerReceiver(argument, parameter, objects) || StringAsInterface(argument, parameter, objects) ||
                        DelegateAsClass(argument, parameter, objects) || VariantInterface(argument, parameter, objects) ||
                        BoxedAsInterface(argument, parameter, objects) || ClassAsDescriptor(argument, parameter, objects) ||
                        TypeClassAsDescriptor(argument, parameter, objects) ? -2 : -1;
            }
            int result = types[offset + constructed];
            bool freshClass = constructed != 0 && result >= FirstClass && !IsValueType(objects, result);
            return result == Void ? start : Push(stack, allocated, start, StackType(result), freshClass);
        }

        // A boxed value type (its static type erased to ObjectReference by `box`) passed where an interface it implements
        // is expected, as WinForms' ToolStripPanelRowControlCollection.GetEnumerator passes `box List<T>.Enumerator` to
        // an IEnumerator parameter. Valid IL, but interface dispatch on a boxed struct is not represented: unsupported
        // (-2), not malformed (-1).
        private static bool BoxedAsInterface(int argument, int parameter, int[] objects) =>
            argument == ObjectReference && parameter >= FirstClass && parameter - FirstClass < objects[0] &&
            IsInterface(objects, parameter);

        // A class or interface reference passed where a closed generic interface it does not implement exactly is
        // expected, as WinForms' ToolStripItemCollection passes its List<IArrangedElement> to
        // Enumerable.Contains<object>(IEnumerable<object>, object). Valid IL through generic variance (ECMA-335
        // II.9.11), which the layouts do not represent: unsupported (-2), not malformed (-1).
        private static bool VariantInterface(int argument, int parameter, int[] objects) =>
            argument >= FirstClass && argument - FirstClass < objects[0] && !IsValueType(objects, argument) &&
            parameter >= FirstClass && parameter - FirstClass < objects[0] && IsInterface(objects, parameter) &&
            PeLibrary.ObjectLayouts.Argument(objects, parameter, 0) >= 0;

        // #401: a value-type constructor's own receiver (`ldarg.0`, ConstructorAddress) passed to an
        // instance method of its type after a branch join, as WinForms' CsWin32 HandleRef<T>::.ctor does
        // (`Handle = obj is null ? default : obj.Handle`). ValueOperands.LowerReceiver binds the receiver
        // only to a straight-line consumer, so this valid IL is unsupported, not malformed.
        private static bool ConstructorReceiver(int argument, int parameter) =>
            argument == ConstructorAddress && IsValueLocation(parameter);

        // Decision 0188: the argument of a descriptor IsAssignableFrom is null, a descriptor or a Type-class value. A real
        // Type subclass instance in that position has no table entry and reaches the helper's unestablished trap.
        internal static bool RelationArgument(int[] objects, int argument, int operation) =>
            argument == NullValue || RuntimeTypeGenericKind.IsDescriptorReceiver(argument) ||
            PeLibrary.ObjectLayouts.IsDescriptorReference(objects, argument);

        // #329 swarm G4: a String passed where an interface is expected. Assignable accepts the interfaces String
        // implements (Stage 784: their layouts are marked, and interface dispatch has a String arm). Any other interface
        // is unverifiable IL, but String is a dedicated representation rather than a class layout with InterfaceImpl
        // rows, so this stays a located -2 (unsupported), never a silent approximation.
        private static bool StringAsInterface(int argument, int parameter, int[] objects) =>
            argument == String && PeLibrary.ObjectLayouts.IsInterface(objects, parameter);

        // A delegate passed where its CoreLib class layout (System.Delegate or MulticastDelegate) is expected, as
        // the receiver of Delegate::DynamicInvoke in Microsoft.Win32.SystemEvents.InvokeMarshaledCallbacks. Verified IL
        // can pass a delegate only to Delegate, MulticastDelegate or Object (already assignable), so this is valid IL.
        // Delegates are compiler-owned references (DelegateReference, EventHandlerReference, DelegateShapes keys), not
        // instances of those class layouts, so the call is unsupported (a located -2, a trap in trapping mode), not
        // malformed.
        private static bool DelegateAsClass(int argument, int parameter, int[] objects) =>
            (argument == PeLibrary.ObjectLayouts.DelegateReference || argument == PeLibrary.ObjectLayouts.EventHandlerReference ||
                PeLibrary.DelegateShapes.IsKey(argument)) &&
            parameter >= PeLibrary.ObjectLayouts.FirstClass && !PeLibrary.ObjectLayouts.IsValueType(objects, parameter) &&
            !PeLibrary.ObjectLayouts.IsInterface(objects, parameter);

        // #401: an array passed where System.Array or an interface it implements is expected, as in
        // Array.ConstrainedCopy(uint[], ...), ICollection.CopyTo(object[], int) or WinForms'
        // ArrangedElementCollection.CopyTo(Array, int). That is valid IL, but arrays are Wasm array
        // vectors (or object-array layouts), not instances of a System.Array class layout, so the
        // call is unsupported, not malformed. The registry has no metadata names here, so any
        // non-array reference class or interface parameter qualifies: an array passed to an
        // unrelated class (invalid IL) is also a located -2 rather than -1.
        private static bool ArrayAsReference(int argument, int parameter, int[] objects)
        {
            bool array = IsArray(argument) || PeLibrary.ObjectLayouts.ArrayElementKey(objects, argument) != 0;
            return array && parameter >= FirstClass && PeLibrary.ObjectLayouts.ArrayElementKey(objects, parameter) == 0 &&
                !IsValueType(objects, parameter);
        }

        // #401: an unmanaged pointer used as a value type's receiver, as C# emits for `p->M()` on an
        // `S*` and CoreLib does for `MethodTable*` (Marshal.StructureToPtr calls
        // `RuntimeHelpers.GetMethodTable(o)->HasInstantiation`). A non-virtual value-type method takes
        // its receiver by value here (decision 0049), so the parameter is the value type itself. The
        // IL is valid but unverifiable (ECMA-335 III.1.8.1.2.3): unsupported, not malformed.
        private static bool PointerReceiver(int argument, int parameter, int[] objects) =>
            (IsNativeInteger(argument) || argument == I32) && parameter >= FirstClass && IsValueType(objects, parameter);

        // An unmanaged pointer passed where a managed byref is expected (`ref *p`), a byref where a
        // pointer is expected, or a byref of another element type (`ref Unsafe.As<int, byte>(...)`
        // style punning, or an array element passed to Unsafe's `ref byte`) is valid unverifiable IL
        // (ECMA-335 III.1.8.1.2.3). Managed locations here are typed GC carriers with no native
        // address, so these are unsupported, not malformed.
        private static bool PointerByrefMix(int argument, int parameter)
        {
            bool pointerArgument = IsNativeInteger(argument) || argument == I32;
            bool byrefArgument = IsManagedLocation(argument) || IsValueLocation(argument);
            bool byrefParameter = IsManagedLocation(parameter) || IsValueLocation(parameter);
            return (pointerArgument || byrefArgument) && byrefParameter || byrefArgument && IsNativeInteger(parameter);
        }

        // #401: a runtime descriptor (a Type, RuntimeTypeHandle, Module or Assembly descriptor) passed
        // where a CoreLib class such as RuntimeType is expected, as CoreLib's Marshal.DestroyStructure
        // does after `structureType is RuntimeType` (`callvirt RuntimeType::GetUnderlyingNativeHandle`).
        // Descriptors are compiler-owned values, not instances of those class layouts, so this valid IL
        // is unsupported, not malformed. A descriptor parameter that accepts it is unaffected.
        // Lane C2 (#329): neither is a class that holds this descriptor kind under decision 0110 (System.Type or
        // MemberInfo for a Type descriptor, Module for a Module descriptor), as in a private helper taking
        // `MemberInfo member` called with typeof(T). That call is a -1 here, so the widening retry verifies it
        // with the descriptor assignable to the class, as for a store to a MemberInfo[] element.
        // Swarm G4 (#232): the converse, a value of a class that holds this descriptor kind (the linked System.Type or
        // MemberInfo layout) where the descriptor representation is expected. WinForms' TypeDescriptor
        // DefaultTypeDescriptor.GetProperties (System.ComponentModel.TypeConverter 1147 IL 0x32) passes its Type field to
        // TypeDescriptionProvider.GetTypeDescriptor, whose dispatcher another call site bound to descriptor parameters.
        // The value may be a user Type subclass rather than a descriptor, so this valid IL is unsupported, not malformed.
        private static bool ClassAsDescriptor(int argument, int parameter, int[] objects) =>
            PeLibrary.RuntimeTypeMetadata.IsStorage(parameter) && argument >= FirstClass && !IsValueType(objects, argument) &&
            DescriptorKind(objects, argument) == parameter;

        // #232: a value held as a class derived from CoreLib's Type (RuntimeType.GetMethodBase's RuntimeType local and
        // parameter) passed where a Type descriptor is expected (Type.op_Inequality). Valid IL whose representations
        // differ (decision 0110), so unsupported (-2), not malformed.
        private static bool TypeClassAsDescriptor(int argument, int parameter, int[] objects) =>
            PeLibrary.RuntimeTypeMetadata.IsStorage(parameter) && argument >= FirstClass && !IsValueType(objects, argument) &&
            PeLibrary.ObjectLayouts.DerivesFromKind(objects, argument, parameter);

        private static bool DescriptorAsClass(int argument, int parameter, int[] objects) =>
            PeLibrary.RuntimeTypeMetadata.IsStorage(argument) && parameter >= FirstClass && !IsValueType(objects, parameter) &&
            !Assignable(argument, parameter, objects) &&
            !(DescriptorKind(objects, parameter) == argument && PeLibrary.ObjectLayouts.IsDescriptorReference(objects, parameter));

        // Retypes each argument a JoinPinnedValue names for the CallPinnedValueNative at `call` from its value cell to
        // Native. Returns 0, or -2 when a joined argument is not a value cell.
        private static int JoinedArguments(int[] records, int call, int[] stack, int depth, int count)
        {
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != JoinPinnedValue || records[slot + 1] != call / Width) continue;
                int position = depth - count + (records[slot + 3] & 31);
                if ((records[slot + 3] & 31) >= count || position < 0 || !IsValueLocation(stack[position])) return -2;
                stack[position] = Native;
            }
            return 0;
        }

        private static int Transition(int[] stack, byte[] allocated, int depth, int kind, int operand, int extra, int[] frame,
            int[] signatures, int[] offsets, int[] arities, int[] objects)
        {
            if (kind == WidenReference)
                return depth > 0 && Assignable(stack[depth - 1], operand, objects)
                    ? Push(stack, allocated, depth - 1, extra == 0 ? ObjectReference : extra) : -2;
            if (kind == LoadStaticByteSpan) return Push(stack, allocated, depth, ReadOnlyByteSpan);
            if (kind == LoadStaticPrimitiveSpan) return Push(stack, allocated, depth, extra);
            if (kind == Vector128WordCall)
            {
                if (!Match(stack, depth, I32)) return -2;
                if (operand == Vector128Operations.Broadcast) return Push(stack, allocated, depth - 1, Vector128Word);
                return Match(stack, depth - 1, Vector128Word) ? Push(stack, allocated, depth - 2, I32) : -2;
            }
            if (kind == TakeStaticByteLocation)
                return Match(stack, depth, ReadOnlyByteSpan) || Match(stack, depth, WritableByteSpan)
                    ? Push(stack, allocated, depth - 1, StaticByteLocation) : -2;
            if (kind == TakeCharacterSpanLocation)
                return Match(stack, depth, WritableCharacterSpan) ? Push(stack, allocated, depth - 1, CharacterLocation) : -2;
            if (kind == TakeReadOnlyCharacterLocation)
                return Match(stack, depth, extra == String ? String : CharacterSpan)
                    ? Push(stack, allocated, depth - 1, ReadOnlyCharacterLocation) : -2;
            // FreshStringMoves: the fresh string's writable characters, and a move between locations.
            if (kind == NativeSpanPointer)
                return Match(stack, depth, WritableCharacterSpan) ? Push(stack, allocated, depth - 1, Native) : -2;
            if (kind == TakeFreshCharacterLocation)
                return Match(stack, depth, String) ? Push(stack, allocated, depth - 1, CharacterLocation) : -2;
            if (kind == MoveCharacters)
                return depth >= 3 && stack[depth - 3] == CharacterLocation &&
                    (stack[depth - 2] == CharacterLocation || stack[depth - 2] == ReadOnlyCharacterLocation) &&
                    (IsNativeInteger(stack[depth - 1]) || stack[depth - 1] == I32) ? depth - 3 : -2;
            if (kind == OffsetStaticByteLocation || kind == OffsetCharacterLocation)
            {
                if (depth < 2) return -2;
                int source = stack[depth - 2];
                if (kind == OffsetCharacterLocation && (extra == StaticByteIntrinsics.CharacterElementOffset ||
                    extra == StaticByteIntrinsics.CharacterElementBack))
                    return (source == CharacterLocation || source == ReadOnlyCharacterLocation || source == Int16Location) &&
                        ArrayIndex(stack, depth) ? depth - 1 : -2;
                int location = kind == OffsetCharacterLocation ? CharacterLocation : StaticByteLocation;
                // #232 (G1b): Add<byte> on a writable byte location (Utf8Utility's `ref byte` writers) stays writable.
                if (kind == OffsetStaticByteLocation && source == WritableByteLocation) location = WritableByteLocation;
                // Add(ref byte, int) sign-extends its int offset, the same i32 on wasm32. A byte offset keeps a
                // read-only character location read-only (Ordinal.EqualsIgnoreCase_Scalar over string data), as the
                // element forms above do: the carrier is the same, and the result stays the source's type.
                return (source == location || kind == OffsetCharacterLocation && source == ReadOnlyCharacterLocation) &&
                    (IsNativeInteger(stack[depth - 1]) ||
                    kind == OffsetStaticByteLocation && stack[depth - 1] == I32) ? depth - 1 : -2;
            }
            if (kind == FixedElementAddress)
                return depth > 0 && (stack[depth - 1] == I32 || IsNativeInteger(stack[depth - 1]))
                    ? Push(stack, allocated, depth - 1, extra) : -2;
            if (kind == LoadStructWord)
            {
                int argument = operand >= 0 && operand < frame.Length ? frame[operand] : 0;
                return PeLibrary.ObjectLayouts.IsValueType(objects, IsValueLocation(argument) ? argument - ValueLocation(0) : argument)
                    ? Push(stack, allocated, depth, I32) : -2;
            }
            if (kind == WriteUnalignedBytes)
                return depth >= 2 && stack[depth - 2] == WritableByteLocation && stack[depth - 1] == I32 ? depth - 2 : -2;
            // Width 5 (lane C3b): ReadUnaligned<nint|nuint>(byte&), four bytes as a native word.
            // Lane A (Stage 840): widths 6 (short), 8 (long), 12 (float), 13 (double).
            if (kind == ReadStaticUInt16 && (extra == 6 || extra == 8 || extra == 12 || extra == 13))
                return Match(stack, depth, StaticByteLocation)
                    ? Push(stack, allocated, depth - 1, extra == 6 ? I32 : extra == 8 ? I64 : extra == 12 ? F32 : F64) : -2;
            if (kind == ReadStaticUInt16 && extra == 5)
                return Match(stack, depth, StaticByteLocation) ? Push(stack, allocated, depth - 1, Native) : -2;
            if (kind == ReadStaticUInt16)
                return Match(stack, depth, StaticByteLocation) ||
                    // ReadUnaligned<uint>(ref As<char, byte>(ref c)): two UTF-16 units (Ordinal.EqualsIgnoreCase_Scalar).
                    extra == 4 && (Match(stack, depth, CharacterLocation) || Match(stack, depth, ReadOnlyCharacterLocation))
                    ? Push(stack, allocated, depth - 1, I32) : -2;
            if (kind == StringByteView)
                return Match(stack, depth, String) ? Push(stack, allocated, depth - 1, StaticByteLocation) : -2;
            if (kind == LoadString || kind == LoadNativeMessage) return Push(stack, allocated, depth, String);
            if (kind == LoadTypeToken) return Push(stack, allocated, depth, PeLibrary.RuntimeTypeMetadata.Handle);
            if (kind == LoadMonoCurrentThread) return Push(stack, allocated, depth, operand);
            // Only an unmanaged pointer (a native int, decision 0060) addresses memory 0.
            // A proven null (NativeZero) spills as Native and raises NullReferenceException
            // at run time, as on the CLR. A managed byref stays a diagnostic.
            if (kind == Monitor)
            {
                // The object, then a timeout for the timed members; TryEnter and Wait push a bool (0144).
                int popped = MonitorWasm.Operands(extra);
                if (depth < popped || !Assignable(stack[depth - popped], ObjectReference, objects) ||
                    popped == 2 && !Match(stack, depth, I32)) return -2;
                return MonitorWasm.Pushes(extra) ? Push(stack, allocated, depth - popped, I32) : depth - popped;
            }
            if (kind == Win32Error)
                return PeLibrary.MarshalErrorMetadata.IsSetter(operand)
                    ? Match(stack, depth, I32) ? depth - 1 : -1
                    : Push(stack, allocated, depth, I32);
            if (kind == LoadManagedCell)
                return Match(stack, depth, extra) ? Push(stack, allocated, depth - 1, CellValue(extra)) : -2;
            if (kind == StoreManagedCell)
                return depth >= 2 && Match(stack, depth - 1, extra) &&
                    Assignable(stack[depth - 1], CellValue(extra), objects) ? depth - 2 : -2;
            if (kind == ClearManagedCell || kind == SetCurrentThreadHandle)
                return Match(stack, depth, extra) ? depth - 1 : -2;
            if (kind == LoadObject || kind == StoreObject || kind == InitializeNative)
            {
                bool store = kind == StoreObject;
                int address = depth - (store ? 2 : 1);
                if (address < 0) return -2;
                // Decision 0194: `this = value` in a value constructor (ldarg.0; ...; stobj S) replaces
                // the receiver aggregate as a whole. Decision 0042's receiver never escapes, so no other
                // reference observes the old value; the copy is complete before the constructor returns.
                if (store && stack[address] == ConstructorAddress)
                    return frame[0] == operand && (stack[depth - 1] == operand || stack[depth - 1] == NullValue) ? address : -2;
                bool managed = stack[address] == ValueLocation(operand);
                if (!managed && (extra <= 0 || !IsNativeInteger(stack[address]))) return -2;
                if (kind == LoadObject) return Push(stack, allocated, address, operand);
                if (store && stack[depth - 1] != operand && (managed || stack[depth - 1] != NullValue)) return -2;
                return address;
            }
            if (kind == NativePointerConstructor)
                return depth > 0 && IsNativeInteger(stack[depth - 1]) ? depth : -2;
            if (kind == PinString)
                return Match(stack, depth, String) ? Push(stack, allocated, depth - 1, Native) : -2;
            if (kind == LocalAllocate)
            {
                // ECMA-335 III.3.47: the size is a native unsigned int (an int32 is accepted).
                // A constant zero (ldc.i4.0; conv.u) is a proven NativeZero, which spills as Native.
                if (depth < 1 || (!IsNativeInteger(stack[depth - 1]) && stack[depth - 1] != I32)) return -2;
                return Push(stack, allocated, depth - 1, Native);
            }
            if (kind == LoadFrameLocation) return Push(stack, allocated, depth, extra);
            if (kind == NativeFrameFieldAddress) return Push(stack, allocated, depth, Native);
            if (kind == LoadSingleFrameSpan) return Push(stack, allocated, depth, extra);
            if (kind == LoadInlineStorage)
                return Push(stack, allocated, depth, extra);
            if (kind == NewObjectSpan)
                return depth >= 2 && stack[depth - 2] == operand && stack[depth - 1] == I32
                    ? Push(stack, allocated, depth - 2, ObjectSpan) : -2;
            if (kind == StringAsSpan || kind == WritableByteArraySpan || kind == ReadOnlyByteArraySpan)
            {
                bool bytes = kind != StringAsSpan;
                if (!Match(stack, depth - operand, bytes ? Bytes : String)) return -2;
                for (int argument = 0; argument < operand; argument++)
                    if (!Match(stack, depth - argument, I32)) return -2;
                return Push(stack, allocated, depth - operand - 1, kind == ReadOnlyByteArraySpan ? ReadOnlyByteSpan :
                    bytes ? WritableByteSpan : CharacterSpan);
            }
            if (kind == CharacterArrayAsSpan || kind == ByteArrayAsSpan || kind == ReadOnlyCharacterArraySpan ||
                kind == Int32ArrayAsSpan || kind == WritableByteArrayAsSpan)
            {
                bool writableBytes = kind == WritableByteArrayAsSpan;
                bool bytes = kind == ByteArrayAsSpan || writableBytes, ints = kind == Int32ArrayAsSpan;
                if (!Match(stack, depth, bytes ? Bytes : ints ? Ints : Chars)) return -2;
                return extra == 0 ? Push(stack, allocated, depth - 1, writableBytes ? WritableByteSpan :
                    bytes ? ReadOnlyByteSpan : ints ? WritableInt32Span :
                    kind == ReadOnlyCharacterArraySpan ? CharacterSpan : WritableCharacterSpan) : depth - 1;
            }
            if (kind == ValueArrayAsSpan)
            {
                // Decision 0211: [T[] or null] -> [Span<T>]; the array is T's cell vector.
                // Decision 0213: [string[] or null] -> [ReadOnlySpan<string>].
                if (!IsVectorSpan(operand) || depth < 1) return -2;
                int vector = FindArray(objects, SpanElement(operand));
                if (vector == 0 || stack[depth - 1] != vector && stack[depth - 1] != NullValue) return -2;
                return Push(stack, allocated, depth - 1, operand);
            }
            if (kind == ValueArrayRangeSpan)
            {
                // [T[] or null, I32 start, I32 length] -> [span]; a null array admits only (0, 0) (SpanWasm.Slice).
                if (!IsVectorSpan(operand) && PrimitiveArrayVector(operand) == 0 || depth < 3 || !Match(stack, depth, I32) ||
                    !Match(stack, depth - 1, I32)) return -2;
                int vector = IsVectorSpan(operand) ? FindArray(objects, SpanElement(operand)) : PrimitiveArrayVector(operand);
                if (vector == 0 || stack[depth - 3] != vector && stack[depth - 3] != NullValue) return -2;
                // Operand 3, when set, is the span local the constructor initializes in place.
                return extra == 0 ? Push(stack, allocated, depth - 3, operand) : depth - 3;
            }
            if (kind == LocationAsSpan)
                // #232: [location, I32 length] -> [span] over the same cells. Lane D (Stage 892): an unmanaged address
                // in the location's place (a fixed buffer through a linear-memory receiver) gives the native view
                // Span<T>(void*, int) builds, for the span types that have one.
                return depth >= 2 && (LocationViews(operand, stack[depth - 2]) ||
                    IsNativeInteger(stack[depth - 2]) && FactorySpans.HasNativeView(operand)) && Match(stack, depth, I32)
                    ? Push(stack, allocated, depth - 2, operand) : -2;
            if (kind == ArrayTailSpan)
            {
                // #232: [char[]/byte[]/int[] or null, I32 start] -> [Span<T>].
                int vector = WritableArrayVector(operand);
                return vector != 0 && depth >= 2 && Match(stack, depth, I32) &&
                    (stack[depth - 2] == vector || stack[depth - 2] == NullValue) ? Push(stack, allocated, depth - 2, operand) : -2;
            }
            if (kind == StackValueSpan)
                return IsValueSpan(operand) && FindArray(objects, SpanElement(operand)) != 0 && Match(stack, depth, I32)
                    ? Push(stack, allocated, depth - 1, operand) : -2;
            if (kind == NativeCharacterSpan || kind == NativeByteSpan || kind == NativeInt32Span)
                return depth >= 2 && IsNativeInteger(stack[depth - 2]) && stack[depth - 1] == I32
                    ? extra == 0 ? Push(stack, allocated, depth - 2,
                        // Operand 1 marks a read-only view: ReadOnlySpan<byte> or ReadOnlySpan<char>.
                        kind == NativeByteSpan ? operand == 1 ? ReadOnlyByteSpan : WritableByteSpan :
                        kind == NativeInt32Span ? WritableInt32Span :
                        // NativeSpanPins: operand 1 marks a ReadOnlySpan<char>(void*, int) view.
                        operand == 1 ? CharacterSpan : WritableCharacterSpan) : depth - 2 : -2;
            if (kind == SpanAsReadOnly)
            {
                bool signed = extra == ReadOnlyInt16Span;
                // #593: Span<int> -> ReadOnlySpan<int> (ValueListBuilder<int>.AsSpan). The descriptor is unchanged;
                // ReadOnlyInt32Span reads and slices accept the native owner a stackalloc'd Span<int> may have.
                if (!signed && Match(stack, depth, WritableInt32Span)) return Push(stack, allocated, depth - 1, ReadOnlyInt32Span);
                return Match(stack, depth, signed ? CharacterSpan : WritableCharacterSpan)
                    ? Push(stack, allocated, depth - 1, signed ? ReadOnlyInt16Span : CharacterSpan) : -2;
            }
            if (kind == ByteSpanAsReadOnly)
                return Match(stack, depth, WritableByteSpan) ? Push(stack, allocated, depth - 1, ReadOnlyByteSpan) : -2;
            if (kind == SpanAddress)
                return (IsWritableSpan(extra) || IsValueSpan(extra)) && Match(stack, depth - 1, extra) && Match(stack, depth, I32)
                    ? Push(stack, allocated, depth - 2, IsValueSpan(extra) ? ValueLocation(SpanElement(extra)) : ElementLocationType(extra)) : -2;
            if (kind == ByteMove)
            {
                // Swarm G4 (#232): [destination, source, nuint length] -> []. Each operand is a byte location or a native
                // address; at least one is a location (two native addresses stay unsupported). A `ref byte` returned by a
                // call (`MemoryMarshal.GetReference<byte>(Span<byte>)` in UnmanagedMemoryStream.ReadCore) is typed
                // StaticByteLocation; both kinds share the location layout, with a byte[] owner or a null (native) one.
                if (depth < 3 || !IsNativeInteger(stack[depth - 1]) && stack[depth - 1] != I32) return -2;
                int destination = stack[depth - 3], source = stack[depth - 2];
                bool destinationLocation = destination == WritableByteLocation || destination == StaticByteLocation;
                bool sourceLocation = source == WritableByteLocation || source == StaticByteLocation;
                return (destinationLocation || IsNativeInteger(destination)) && (sourceLocation || IsNativeInteger(source)) &&
                    (destinationLocation || sourceLocation) ? depth - 3 : -2;
            }
            if (kind == CharacterMove)
                // #232: [CharacterLocation destination, character source, nuint count] -> [].
                return depth >= 3 && stack[depth - 3] == CharacterLocation &&
                    (stack[depth - 2] == CharacterLocation || stack[depth - 2] == ReadOnlyCharacterLocation) &&
                    (IsNativeInteger(stack[depth - 1]) || stack[depth - 1] == I32) ? depth - 3 : -2;
            if (kind == SpanToArray)
                return ToArrayVector(extra) != 0 && Match(stack, depth, extra) ? Push(stack, allocated, depth - 1, ToArrayVector(extra)) : -2;
            if (kind == SpanReference)
                return ReferenceLocationType(extra) != 0 && Match(stack, depth, extra)
                    ? Push(stack, allocated, depth - 1, operand == BooleanLocation ? BooleanLocation : ReferenceLocationType(extra)) : -2;
            if (kind == SpanLength || kind == SpanIsEmpty)
                return Match(stack, depth, extra) ? Push(stack, allocated, depth - 1, I32) : -2;
            if (kind == SpanFill)
                return SpanFillWasm.Supports(extra) && depth >= 2 && stack[depth - 1] == I32 && Match(stack, depth - 1, extra)
                    ? depth - 2 : -2;
            if (kind == SpanClear)
                return SpanClearWasm.Supports(extra) && Match(stack, depth, extra) ? depth - 1 : -2;
            if (kind == ArrayClear)
            {
                int start = depth - operand;
                if (start < 0 || operand == 3 && (!Match(stack, depth - 1, I32) || !Match(stack, depth, I32))) return -1;
                return ArrayClearWasm.IsVector(objects, stack[start]) ? start : -2;
            }
            if (kind == ArrayCopy)
            {
                int start = depth - operand;
                if (start < 0 || !Match(stack, depth, I32)) return -1;
                if (operand == 5 && (stack[start + 1] != I32 || stack[start + 3] != I32)) return -1;
                // Buffer.BlockCopy counts bytes: only arrays of one-byte elements (the Bytes heap) have
                // byte offsets that are element indices. Any other array stays diagnosed.
                if ((extra & ArrayCopyMetadata.BlockCopy) != 0)
                    return stack[start] == Bytes && stack[start + 2] == Bytes ? start : -2;
                int vector = ArrayCopyWasm.Vector(objects, stack[start], stack[start + (operand == 3 ? 1 : 2)],
                    (extra & ArrayCopyElements.Exact) != 0);
                // Decision 0218: a reference-element vector into an Array-typed destination (ArrayCopyInto).
                if (vector == 0 && ArrayCopyInto.IsDynamic(objects, stack[start], stack[start + (operand == 3 ? 1 : 2)]))
                    return start;
                return vector == 0 ? -2 : start;
            }
            if (kind == SpanSlice)
                return Match(stack, depth - operand, extra) && Match(stack, depth, I32) &&
                    (operand == 1 || Match(stack, depth - 1, I32))
                    ? Push(stack, allocated, depth - operand - 1, extra) : -2;
            if (kind == SpanRead)
                // #232 (G1b): a native-integer index reads the same way (StaticPrimitiveSpans' Unsafe.Add(ref table, nint)).
                return Match(stack, depth - 1, extra) && (Match(stack, depth, I32) || depth > 0 && IsNativeInteger(stack[depth - 1]))
                    ? Push(stack, allocated, depth - 2, extra == ObjectSpan ? ObjectReference : IsReferenceSpan(extra) ? SpanElement(extra) :
                        extra == ReadOnlyInt64Span ? I64 : I32) : -2;
            if (kind == ObjectElementAddress)
            {
                if (depth < 2 || !ArrayIndex(stack, depth)) return -1;
                int array = stack[depth - 2];
                if (array != operand && array != NullValue) return -2;
                int classElement = extra >= FirstClass ? 0 : ClassElementLocations.Location(objects, operand);
                int location = extra >= FirstClass ? ValueLocation(extra) : classElement != 0 ? classElement : operand == Ints ? Int32Location :
                    operand == Longs ? Int64Location : operand == NativeVector ? NativeIntLocation : operand == Bytes ? WritableByteLocation :
                    operand == Chars ? CharacterLocation : ObjectLocation;
                return Push(stack, allocated, depth - 2, location);
            }
            if (kind == LoadObjectIndirect)
            {
                if (depth < 1 || !IsReferenceLocation(stack[depth - 1])) return -2;
                return Push(stack, allocated, depth - 1, CellValue(stack[depth - 1]));
            }
            if (kind == StoreObjectIndirect)
            {
                if (depth < 2) return -2;
                int type = stack[depth - 2];
                return IsReferenceLocation(type) && Assignable(stack[depth - 1], CellValue(type), objects) ? depth - 2 : -2;
            }
            if (kind == LoadIndirect)
            {
                if (depth < 1) return -2;
                int address = stack[depth - 1];
                if (FixedBufferElements.IsLocation(address))
                    return FixedBufferElements.OpcodeWidth(operand) == FixedBufferElements.Width(address)
                        ? Push(stack, allocated, depth - 1, IndirectType(operand)) : -2;
                if (!IsNativeInteger(address) && (address != CharacterLocation && address != ReadOnlyCharacterLocation || operand != 0x49) &&
                    (address != Int16Location || operand != 0x48) &&
                    (address != BooleanLocation && address != StaticByteLocation && address != WritableByteLocation || operand != 0x47) &&
                    (address != Int32Location || operand != 0x4a && operand != 0x4b) &&
                    (address != Int64Location || operand != 0x4c) &&
                    (address != SingleLocation || operand != 0x4e) && (address != DoubleLocation || operand != 0x4f) &&
                    (address != NativeIntLocation || operand != 0x4d)) return -2;
                return Push(stack, allocated, depth - 1, IndirectType(operand));
            }
            if (kind == StoreIndirect)
            {
                if (depth < 2 || !IndirectValue(operand, stack[depth - 1])) return -2;
                int address = stack[depth - 2];
                // #232 (G1b): a fixed-buffer element of `this`, written only through a real managed location (a snapshot
                // receiver's writes stay diagnosed, decision 0049).
                if (FixedBufferElements.IsLocation(address))
                    return FixedBufferElements.OpcodeWidth(operand) == FixedBufferElements.Width(address) &&
                        frame.Length > 0 && IsValueLocation(frame[0]) ? depth - 2 : -2;
                if (!IsNativeInteger(address) && (!IsPacked16Location(address) || operand != 0x53) &&
                    (address != BooleanLocation && address != WritableByteLocation || operand != 0x52) &&
                    (address != Int32Location || operand != 0x54) &&
                    (address != Int64Location || operand != 0x55) && (address != NativeIntLocation || operand != 0xdf) &&
                    (address != SingleLocation || operand != 0x56) && (address != DoubleLocation || operand != 0x57)) return -2;
                return depth - 2;
            }
            if (kind == GetObjectType)
            {
                if (depth == 0) return -1;
                int receiver = stack[depth - 1];
                // Decision 0110: a descriptor's GetType is RuntimeType, which this path does not produce.
                if (PeLibrary.ObjectLayouts.MayHoldDescriptor(objects, receiver)) return -2;
                if (receiver != NullValue && receiver != ObjectReference && receiver != String && !IsArray(receiver) &&
                    (receiver < FirstClass || receiver >= ConstructorAddress ||
                    IsValueType(objects, receiver))) return -2;
                return Push(stack, allocated, depth - 1, PeLibrary.RuntimeTypeMetadata.Type);
            }
            if (kind == EnumHasFlag)
                return depth >= 2 && Match(stack, depth, operand) && Match(stack, depth - 1, operand)
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == JoinManyStrings)
            {
                for (int i = 0; i < extra; i++)
                    if (!Match(stack, depth - i, String)) return -1;
                return Push(stack, allocated, depth - extra, String);
            }
            if (kind == JoinStringSpans && extra == CoreStringJoin.NoSeparator)
                return Match(stack, depth, ReferenceSpan(String)) ? Push(stack, allocated, depth - 1, String) : -2;
            if (kind == JoinStringSpans)
                return (Match(stack, depth - 1, CharacterSpan) || Match(stack, depth - 1, WritableCharacterSpan)) &&
                    Match(stack, depth, ReferenceSpan(String)) ? Push(stack, allocated, depth - 2, String) : -2;
            if (kind == JoinStringArray)
            {
                int vector = PeLibrary.ObjectLayouts.FindArray(objects, String);
                return vector != 0 && Match(stack, depth, vector) ? Push(stack, allocated, depth - 1, String) : -2;
            }
            if (kind == FormatPrimitive)
                return Match(stack, depth, extra == PrimitiveFormatting.ValueReceiver
                    ? PrimitiveFormatting.ReceiverValue(operand) : PrimitiveFormatting.ReceiverLocation(operand))
                    ? Push(stack, allocated, depth - 1, String) : -2;
            if (kind == FormatEnum)
                return Match(stack, depth, EnumFormatting.StackStorage(extra))
                    ? Push(stack, allocated, depth - 1, String) : -2;
            if (kind == EqualRuntimeDescriptors)
                return Match(stack, depth, operand) && Match(stack, depth - 1, operand)
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == TypeFromHandle)
                return depth > 0 && stack[depth - 1] == PeLibrary.RuntimeTypeMetadata.Handle
                    ? Push(stack, allocated, depth - 1, PeLibrary.RuntimeTypeMetadata.Type) : -1;
            if (kind == TypeToHandle)
                return depth > 0 && stack[depth - 1] == PeLibrary.RuntimeTypeMetadata.Type
                    ? Push(stack, allocated, depth - 1, PeLibrary.RuntimeTypeMetadata.Handle) : -1;
            // [] -> [writer]; [writer, string-or-null] -> []; [writer] -> [] for WriteLine().
            if (kind == ConsoleWriter) return Push(stack, allocated, depth, PeLibrary.ConsoleStorage.Writer);
            if (kind == ConsoleReadLine) return Push(stack, allocated, depth, String);
            // Stage 156 (decision 0083): [] -> [i32] for the presence check; helpers leave the
            // stack unchanged; CallNative has the shape of the thunk's own method (operand).
            if (kind == NativePresent) return Push(stack, allocated, depth, I32);
            if (kind == NativeHelper) return depth;
            if (kind == CallNative)
                return CallShape(stack, allocated, depth, signatures, offsets[operand], arities[operand], 0, objects);
            if (kind == ConsoleWrite)
            {
                int writer = operand == PeLibrary.ConsoleMetadata.WriteEmptyLine || operand == PeLibrary.ConsoleMetadata.Flush
                    ? depth - 1 : depth - 2;
                if (writer < 0 || stack[writer] != PeLibrary.ConsoleStorage.Writer) return -1;
                return writer == depth - 1 || Match(stack, depth, String) ? writer : -1;
            }
            if (kind == ClearValue || kind == ResourceLookup) return depth;
            if (kind == NullLiteral) return Push(stack, allocated, depth, NullValue);
            if (kind == LoadEventArgsEmpty || kind == NewEventArgs) return Push(stack, allocated, depth, EventArgsReference);
            if (kind == NewRootObject) return Push(stack, allocated, depth, ObjectReference, true);
            if (kind == DelegateEquality)
                return depth >= 2 && Assignable(stack[depth - 1], DelegateReference, objects) &&
                    Assignable(stack[depth - 2], DelegateReference, objects) ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == CombineHandler || kind == RemoveHandler)
            {
                if (depth < 2 || !Assignable(stack[depth - 1], DelegateReference, objects) ||
                    !Assignable(stack[depth - 2], DelegateReference, objects)) return -2;
                // Decision 0092: the result keeps a nominal type only when both operands prove it
                // (the same EventHandler or general key, or a null literal). Otherwise it is a
                // System.Delegate, and a later cast checks the nominal type at run time.
                int left = stack[depth - 2], right = stack[depth - 1];
                int combined = left == right ? left : left == NullValue ? right : right == NullValue ? left : DelegateReference;
                return Push(stack, allocated, depth - 2, combined == NullValue ? DelegateReference : combined);
            }
            if (kind == CastHandler)
            {
                // castclass/isinst EventHandler or a general delegate key (operand). A Delegate,
                // object or other invocation-list value is checked at run time; heap-3 delegates
                // (Func<int>, SpanAction) are a different family and stay diagnosed.
                if (depth == 0) return -2;
                int source = stack[depth - 1];
                if (source == NullValue || source == operand) return depth;
                if (source != ObjectReference && !Assignable(source, DelegateReference, objects)) return -2;
                stack[depth - 1] = operand;
                return depth;
            }
            if (kind == BoxAggregateToInterface)
                return depth > 0 && stack[depth - 1] == FieldAccess.Owner(operand)
                    ? Push(stack, allocated, depth - 1, FieldAccess.Storage(operand)) : -2;
            if (kind == BoxAggregate || kind == UnboxAggregate || kind == UnboxAggregateAddress || kind == TestAggregateBox)
            {
                if (depth == 0) return -2;
                int source = stack[depth - 1];
                if (kind == BoxAggregate)
                    return source == operand ? Push(stack, allocated, depth - 1, ObjectReference) : -2;
                if (source != NullValue && (!IsObjectReference(source) || IsValueType(objects, source))) return -2;
                int result = kind == UnboxAggregateAddress ? ValueLocation(operand) :
                    kind == UnboxAggregate ? operand : ObjectReference;
                return Push(stack, allocated, depth - 1, result);
            }
            if (kind == CompareExchangeElement)
            {
                // [T[], int32, T, T] -> [T] (ElementCompareExchange).
                if (depth < 4) return -1;
                int array = stack[depth - 4];
                if (array != NullValue && array != operand || stack[depth - 3] != I32) return -1;
                int value = stack[depth - 2], comparand = stack[depth - 1];
                if (value != NullValue && !Assignable(value, extra, objects) ||
                    comparand != NullValue && !Assignable(comparand, extra, objects)) return -2;
                return Push(stack, allocated, depth - 4, extra);
            }
            if (kind == UnboxNullableValue)
            {
                // [object] -> [Nullable<T>]; the auxiliary field is the Nullable<T> layout.
                if (depth < 1) return -1;
                int source = stack[depth - 1];
                if (source != NullValue && !IsReference(source) || IsValueType(objects, source)) return -1;
                return Push(stack, allocated, depth - 1, extra);
            }
            if (kind == BoxValue || kind == UnboxValue || kind == TestBox)
            {
                if (depth < 1) return -1;
                int source = stack[depth - 1], storage = PrimitiveBoxing.Storage(operand);
                if (kind == BoxValue)
                    return Assignable(source, storage, objects)
                        ? Push(stack, allocated, depth - 1, ObjectReference) : -1;
                if (source != NullValue && !IsReference(source) || IsValueType(objects, source)) return -1;
                return Push(stack, allocated, depth - 1, kind == UnboxValue ? StackType(storage) : ObjectReference);
            }
            if (kind == CastClass || kind == TestClass)
            {
                if (depth < 1) return -1;
                int source = stack[depth - 1];
                if (source != NullValue && (!IsReference(source) || IsValueType(objects, source))) return -1;
                // Decision 0110: a descriptor is not an instance of a Type subclass or interface layout.
                // #232: a checked interface test is exact for a descriptor too. RuntimeInterfaceTests.Bind binds it only
                // when no descriptor type (RuntimeType, RuntimeAssembly, RuntimeModule) implements the interface, and
                // the membership function matches no descriptor heap, so a descriptor gives null (isinst) or
                // InvalidCastException (castclass), as on the CLR (DefaultInterpolatedStringHandler's `is IFormattable`).
                if (PeLibrary.ObjectLayouts.MayHoldDescriptor(objects, source) && operand != ObjectReference &&
                    operand != PeLibrary.RuntimeTypeMetadata.Type && operand != PeLibrary.RuntimeTypeMetadata.Module &&
                    !PeLibrary.ObjectLayouts.IsDescriptorReference(objects, operand) &&
                    !(extra == ReferenceCastWasm.CheckedInterface && IsInterface(objects, operand)) &&
                    // Decision 0217: the EventArgs test matches only EventArgs heaps, never a descriptor's.
                    extra != ReferenceCastWasm.EventArgsTest &&
                    // A descriptor is not an array: the covariant vector test gives null or InvalidCastException.
                    extra != ReferenceCastWasm.CovariantVector) return -2;
                // Closed interface casts without a runtime test require
                // existing nominal assignability in the CLI stack state.
                if (extra == ReferenceCastWasm.ProvenInterface && !Assignable(source, operand, objects)) return -2;
                return Push(stack, allocated, depth - 1, operand);
            }
            if (kind == StringEquals)
                return Match(stack, depth, String) && Match(stack, depth - 1, String)
                    ? Push(stack, allocated, depth - 2, I32) : -1;
            if (kind == JoinStrings)
                return Match(stack, depth, String) && Match(stack, depth - 1, String)
                    ? Push(stack, allocated, depth - 2, String) : -1;
            if (kind == PinStaticBytes || kind == LoadStaticRvaPointer) return Push(stack, allocated, depth, Native);
            if (kind == PinScopedValue)
                return Match(stack, depth, frame[0]) && frame[operand] == Native ? depth - 1 : -2;
            if (kind == CopyCharacterSpan)
                return Match(stack, depth, extra == WritableInt32Span ? WritableInt32Span : WritableCharacterSpan) &&
                    Match(stack, depth - 1, extra) ? depth - 2 : -2;
            if (kind == TryCopyCharacterSpan)
                return Match(stack, depth, WritableCharacterSpan) && Match(stack, depth - 1, extra)
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            // #232: Number.TryUInt32ToDecStr<char> / TryUInt64ToDecStr<char> (IntegerSpanFormatting).
            // #232 (G1b): the padded form takes `int digits` between the value and the destination.
            if (kind == FormatDecimalIntoSpan && extra == IntegerSpanFormatting.Padded)
                return depth >= 4 && Match(stack, depth, Int32Location) && Match(stack, depth - 1, WritableCharacterSpan) &&
                    Match(stack, depth - 2, I32) && Match(stack, depth - 3, operand == IntegerSpanFormatting.Wide ? I64 : I32)
                    ? Push(stack, allocated, depth - 4, I32) : -2;
            if (kind == FormatDecimalIntoSpan)
                return depth >= 3 && Match(stack, depth, Int32Location) && Match(stack, depth - 1, WritableCharacterSpan) &&
                    Match(stack, depth - 2, operand == IntegerSpanFormatting.Wide ? I64 : I32)
                    ? Push(stack, allocated, depth - 3, I32) : -2;
            // #232: Number.TryInt32ToHexStr<char> / TryInt64ToHexStr<char>; hexBase is a char, an int32 on the stack.
            if (kind == FormatHexIntoSpan)
                return depth >= 5 && Match(stack, depth, Int32Location) && Match(stack, depth - 1, WritableCharacterSpan) &&
                    Match(stack, depth - 2, I32) && StackType(stack[depth - 4]) == I32 &&
                    Match(stack, depth - 4, operand == IntegerSpanFormatting.Wide ? I64 : I32)
                    ? Push(stack, allocated, depth - 5, I32) : -2;
            if (kind == CompareCharacterSpans)
                return depth >= 2 && (Match(stack, depth, CharacterSpan) || Match(stack, depth, WritableCharacterSpan)) &&
                    (Match(stack, depth - 1, CharacterSpan) || Match(stack, depth - 1, WritableCharacterSpan))
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == FindCharacterInSpan)
                return Match(stack, depth - operand + 1, CharacterSpan) && Match(stack, depth, I32) &&
                    (operand == 2 || operand == 3 && Match(stack, depth - 1, I32) ||
                        operand == 4 && Match(stack, depth - 1, I32) && Match(stack, depth - 2, I32))
                    ? Push(stack, allocated, depth - operand, I32) : -2;
            if (kind == EqualCharacterSpans)
                return Match(stack, depth, extra) && Match(stack, depth - 1, extra)
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == StringFromChars)
                return Match(stack, depth, Chars) ? Push(stack, allocated, depth - 1, String) : -1;
            if (kind == StringFromSpan)
                return Match(stack, depth, extra) ? Push(stack, allocated, depth - 1, String) : -1;
            if (kind == CopyBlockUnaligned)
                return depth >= 3 && IsNativeInteger(stack[depth - 3]) && stack[depth - 1] == I32 &&
                    (IsNativeInteger(stack[depth - 2]) || stack[depth - 2] == StaticByteLocation) ? depth - 3 : -2;
            // initblk and a stackalloc initializer's data copy write linear memory only; a managed
            // destination (a byref into an object) stays a located -2.
            if (kind == InitializeBlock)
                return depth >= 3 && IsNativeInteger(stack[depth - 3]) && stack[depth - 2] == I32 && stack[depth - 1] == I32
                    ? depth - 3 : -2;
            // #273: Ascii case conversion over char views, writing its count through an int location.
            if (kind == AsciiChangeCase)
            {
                bool inPlace = (operand & AsciiCaseConversions.InPlace) != 0;
                int arguments = inPlace ? 2 : 3;
                if (depth < arguments || stack[depth - 1] != Int32Location || stack[depth - 2] != WritableCharacterSpan ||
                    !inPlace && stack[depth - 3] != CharacterSpan) return -2;
                return Push(stack, allocated, depth - arguments, I32);
            }
            if (kind == StaticDataCopy)
                return depth >= 2 && IsNativeInteger(stack[depth - 2]) && stack[depth - 1] == I32 ? depth - 2 : -2;
            // Decision 0222: [ReadOnlySpan<byte>, count] -> [StructByteSpan]; [StructByteSpan, index] -> [T], T in extra.
            if (kind == CreateStructByteSpan)
                return Match(stack, depth - 1, ReadOnlyByteSpan) && Match(stack, depth, I32) && operand > 0
                    ? Push(stack, allocated, depth - 2, StructByteSpan) : -2;
            // Decision 0222 amendment: [Span<T>] -> [StructByteSpan] over T[]'s cells, and the read-only pin's address.
            if (kind == CellStructByteSpan)
                return Match(stack, depth, ValueSpan(extra)) && operand > 0 ? Push(stack, allocated, depth - 1, StructByteSpan) : -2;
            if (kind == PinStructByteSpan)
                return Match(stack, depth, StructByteSpan) && operand > 0 ? Push(stack, allocated, depth - 1, Native) : -2;
            // Decision 0238 amendment: [T location] -> [Span<byte>] over the value cell, and [view, index] -> [byte location].
            if (kind == ValueByteView)
                return Match(stack, depth, ValueLocation(extra)) && operand > 0 ? Push(stack, allocated, depth - 1, WritableByteSpan) : -2;
            if (kind == ValueByteAddress)
                return Match(stack, depth - 1, WritableByteSpan) && Match(stack, depth, I32)
                    ? Push(stack, allocated, depth - 2, WritableByteLocation) : -2;
            if (kind == ReadByteElement)
                return Match(stack, depth - 1, StructByteSpan) && Match(stack, depth, I32) && extra >= PeLibrary.ObjectLayouts.FirstClass
                    ? Push(stack, allocated, depth - 2, extra) : -2;
            // Decision 0222: [ReadOnlySpan<byte>] -> [T], T in extra.
            if (kind == ReadByteValue)
                return Match(stack, depth, ReadOnlyByteSpan) && extra >= PeLibrary.ObjectLayouts.FirstClass
                    ? Push(stack, allocated, depth - 1, extra) : -2;
            if (kind == PinCharacterSpan)
                return Match(stack, depth, extra) ? Push(stack, allocated, depth - 1, Native) : -2;
            if (kind == AllocateString)
                return Match(stack, depth, Native) || Match(stack, depth, I32) ? Push(stack, allocated, depth - 1, String) : -1;
            if (kind == NativeUtf16Length)
                return Match(stack, depth, Native) ? Push(stack, allocated, depth - 1, I32) : -2;
            if (kind == ScalarBitCast)
                return Match(stack, depth, operand) ? Push(stack, allocated, depth - 1, extra) : -2;
            if (kind == CopyNativeConstructionString)
                return Match(stack, depth - 2, String) && Match(stack, depth - 1, Native) &&
                    Match(stack, depth, Native) ? depth - 3 : -2;
            if (kind == CopyConstructionString)
                return Match(stack, depth - 2, String) && Match(stack, depth - 1, I32) &&
                    Match(stack, depth, String) ? depth - 3 : -1;
            if (kind == StringConstructionSpan)
                return Match(stack, depth, I32) && Match(stack, depth - 1, String)
                    ? Push(stack, allocated, depth - 2, WritableCharacterSpan) : -1;
            if (kind == StringRange)
                return Match(stack, depth - 2, String) && Match(stack, depth - 1, I32) && Match(stack, depth, I32)
                    ? Push(stack, allocated, depth - 3, String) : -2;
            if (kind == StringLength || kind == StringFirstCodeUnit)
                return Match(stack, depth, String) ? Push(stack, allocated, depth - 1, I32) : -1;
            if (kind == StringCharacter || kind == StringContainsCodeUnit)
                return Match(stack, depth, I32) && Match(stack, depth - 1, String)
                    ? Push(stack, allocated, depth - 2, I32) : -1;
            if (kind == LoadFunction) return Push(stack, allocated, depth, MethodPointer);
            if (kind == LoadVirtualFunction)
                return depth >= 1 && IsReference(stack[depth - 1]) ? Push(stack, allocated, depth - 1, MethodPointer) : -2;
            // Decision 0078: a function pointer is a native int; calli takes it last.
            if (kind == FunctionAddress) return Push(stack, allocated, depth, Native);
            // Unsafe.AsPointer preserves an address that already lives in memory 0.
            // A managed heap location requires separate pinning support.
            // Unsafe.AsPointer(ref byte) over a byte location (NumberBuffer.DigitsPtr): its linear address
            // when the location is native-backed; the emitter traps for a managed owner.
            if (kind == NativeAddressView && extra == StaticByteLocation && Match(stack, depth, StaticByteLocation))
                return Push(stack, allocated, depth - 1, Native);
            if (kind == NativeAddressView || kind == NativeFieldPointer)
                return depth > 0 && IsNativeInteger(stack[depth - 1]) ? depth : -2;
            if (kind == ReinterpretManagedLocation)
            {
                // Unsafe.As<char, char> preserves the address and its readonly provenance.
                if (operand == CharacterLocation && extra == CharacterLocation &&
                    Match(stack, depth, ReadOnlyCharacterLocation)) return depth;
                return Match(stack, depth, operand) ? Push(stack, allocated, depth - 1, extra) : -2;
            }
            if (kind == NullManagedLocation) return Push(stack, allocated, depth, extra);
            if (kind == TestNullLocation)
            {
                if (depth == 0) return -2;
                int address = stack[depth - 1];
                return IsNativeInteger(address) || extra != 0 && address == extra ||
                    address == ReadOnlyCharacterLocation && extra == CharacterLocation
                    ? Push(stack, allocated, depth - 1, I32) : -2;
            }
            if (kind == CallPinnedCharacterNative && extra != 0)
            {
                // Decision 0145 thunk mode: a P/Invoke thunk call whose argument extra - 1 is the
                // pinned character location; the thunk receives its native address (char*).
                int count = arities[operand], position = depth - count + extra - 1;
                if (position < 0 || position >= depth || stack[position] != CharacterLocation) return -2;
                stack[position] = Native;
                return CallShape(stack, allocated, depth, signatures, offsets[operand], count, 0, objects);
            }
            if (kind == CallPinnedScalarNative)
            {
                // Decision 0186: each argument whose bit is set in extra is a pinned scalar cell; the
                // thunk receives a native address of its value (int*, long* or nint*).
                int count = arities[operand], first = depth - count;
                if (extra == 0 || first < 0 || count > 31 || extra >> count != 0) return -2;
                for (int i = 0; i < count; i++)
                {
                    if ((extra >> i & 1) == 0) continue;
                    if (!ScopedCharacterPins.IsScalarCell(stack[first + i])) return -2;
                    stack[first + i] = Native;
                }
                return CallShape(stack, allocated, depth, signatures, offsets[operand], count, 0, objects);
            }
            if (kind == LendValueBegin)
                return IsValueLocation(frame[operand]) ? Push(stack, allocated, depth, Native) : -2;
            if (kind == LendScalarBegin)
                return ScopedCharacterPins.IsScalarCell(frame[operand]) ? Push(stack, allocated, depth, Native) : -2;
            if (kind == CallPinnedValueNative)
            {
                // Decision 0186 (struct amendment): argument extra & 31 is a pinned value cell; the
                // thunk receives the native address of a copy of its struct (T*).
                int count = arities[operand], at = extra & 31, position = depth - count + at;
                if (at >= count || position < 0 || !IsValueLocation(stack[position])) return -2;
                stack[position] = Native;
                return CallShape(stack, allocated, depth, signatures, offsets[operand], count, 0, objects);
            }
            if (kind == CallDynamicNative || kind == CallPinnedCharacterNative)
            {
                if (depth < 3 || !IsNativeInteger(stack[depth - 1]) || stack[depth - 3] != I32) return -2;
                if (kind == CallPinnedCharacterNative ? stack[depth - 2] != CharacterLocation :
                    !IsNativeInteger(stack[depth - 2])) return -2;
                return Push(stack, allocated, depth - 3, I32);
            }
            if (kind == CallNativeIndirect)
            {
                if (depth < 2 || !IsNativeInteger(stack[depth - 1]) || !IsNativeInteger(stack[depth - 2])) return -2;
                return Push(stack, allocated, depth - 2, extra);
            }
            if (kind == CallComCookieLookup)
            {
                if (depth < 5 || !IsNativeInteger(stack[depth - 1]) || !IsNativeInteger(stack[depth - 2]) ||
                    !IsNativeInteger(stack[depth - 3]) || stack[depth - 4] != I32 || !IsNativeInteger(stack[depth - 5])) return -2;
                return Push(stack, allocated, depth - 5, extra);
            }
            if (kind == CallIndirect || kind == CallUnmanagedIndirect)
            {
                int arity = arities[operand], shape = offsets[operand];
                if (depth < arity + 1 || !IsNativeInteger(stack[depth - 1])) return -2;
                int start = depth - 1 - arity;
                for (int i = 0; i < arity; i++)
                    if (!Assignable(stack[start + i], signatures[shape + 1 + i], objects)) return -1;
                int returned = signatures[shape];
                return returned == Void ? start : Push(stack, allocated, start, StackType(returned));
            }
            if (kind == NewDelegate)
            {
                // The target is the delegate's receiver (extra) or, for an instance method, any
                // subclass of it: the closure keeps it as eqref and the thunk casts it back.
                if (!Match(stack, depth, MethodPointer) || depth < 2 || stack[depth - 2] != extra &&
                    (extra == NullValue || stack[depth - 2] == NullValue || !Assignable(stack[depth - 2], extra, objects)))
                    return -1;
                return Push(stack, allocated, depth - 2, operand);
            }
            if (kind == AssemblyAttributesCall)
            {
                // Decision 0229: [Assembly, Type, bool] -> [Attribute[]].
                if (depth < 3 || stack[depth - 3] != NullValue && !Assignable(stack[depth - 3], PeLibrary.RuntimeTypeMetadata.Assembly, objects) ||
                    stack[depth - 2] != NullValue && !Assignable(stack[depth - 2], PeLibrary.RuntimeTypeMetadata.Type, objects)) return -1;
                return Push(stack, allocated, depth - 3, operand);
            }
            if (kind == AssemblyAttributeDefined)
            {
                if (depth < 3 || stack[depth - 3] != NullValue && !Assignable(stack[depth - 3], PeLibrary.RuntimeTypeMetadata.Assembly, objects) ||
                    stack[depth - 2] != NullValue && !Assignable(stack[depth - 2], PeLibrary.RuntimeTypeMetadata.Type, objects)) return -1;
                return Push(stack, allocated, depth - 3, I32);
            }
            if (kind == DynamicInvokeDelegate)
            {
                // Decision 0227: [delegate, object[] or null] -> [object].
                if (depth < 2 || !Assignable(stack[depth - 2], DelegateReference, objects) ||
                    stack[depth - 1] != NullValue && !Assignable(stack[depth - 1], operand, objects)) return -1;
                return Push(stack, allocated, depth - 2, ObjectReference);
            }
            if (kind == InvokeDelegate)
            {
                if (operand == CharacterSpanCallback)
                    return depth >= 3 && IsNativeInteger(stack[depth - 1]) &&
                        Match(stack, depth - 1, WritableCharacterSpan) && Match(stack, depth - 2, CharacterSpanCallback)
                        ? depth - 3 : -2;
                if (operand == EventHandlerReference)
                    // Decision 0217: the arguments may be an EventArgs subclass, which passes unchanged as eqref.
                    return depth >= 3 && Assignable(stack[depth - 1], EventArgsReference, objects) &&
                        Assignable(stack[depth - 2], ObjectReference, objects) && Match(stack, depth - 2, EventHandlerReference)
                        ? depth - 3 : -1;
                if (!Match(stack, depth, Delegate)) return -1;
                return Push(stack, allocated, depth - 1, I32);
            }
            if (kind == Load) return Push(stack, allocated, depth, StackType(frame[operand]));
            if (kind == Constant || kind == WideConstant)
                return Push(stack, allocated, depth, kind == WideConstant ? I64 : I32);
            if (kind == SingleConstant || kind == DoubleConstant)
                return Push(stack, allocated, depth, kind == SingleConstant ? F32 : F64);
            if (kind == Store)
            {
                if (depth == 0) return -1;
                int source = stack[depth - 1];
                // A pinned char& local can already hold an address produced by
                // a string copy. A general managed UTF-16 alias still needs
                // pinning semantics before it can be exposed to memory 0.
                if (extra == PinnedLocals.Character && (source == CharacterLocation || source == ReadOnlyCharacterLocation)) return -2;
                if (source == ReadOnlyCharacterLocation && frame[operand] != ReadOnlyCharacterLocation) return -2;
                // `fixed (T* p = &byrefParameter)` stores a managed byref into a pinned local; pinning
                // a general managed location needs native-backed byrefs, like the call case.
                if (Assignable(source, frame[operand], objects)) return depth - 1;
                // A value constructor's own receiver (ldarg.0, ConstructorAddress) stored to a byref local, as
                // CoreLib's TIME_ZONE_INFORMATION..ctor pins it (`fixed (TIME_ZONE_INFORMATION* to = &this)`): valid
                // IL, but the receiver has no addressable representation, so it is a located -2, not malformed.
                if (source == ConstructorAddress) return -2;
                // Lane C2 (#329): a native address stored to a pointer local whose pointee has no native layout (the
                // null-only PointerStorage.NullPointer, such as CoreLib's NlsEnumCalendarsData*, which holds a List<T>, in
                // CalendarData.EnumCalendarsCallback) is valid IL that StandardWasm cannot represent: unsupported, not malformed.
                if (frame[operand] == NullPointer && (source == Native || source == NativeZero)) return -2;
                // Swarm G4 (#232): a Type descriptor stored to a System.Type-class local, or the converse, as WinForms'
                // Formatter.FormatObject (System.Windows.Forms 18401 IL 0x12) keeps its descriptor-bound Type parameter in
                // a Type local: valid IL whose representations differ (decision 0110), so unsupported, not malformed.
                return PointerByrefMix(source, frame[operand]) || DescriptorAsClass(source, frame[operand], objects) ||
                    ClassAsDescriptor(source, frame[operand], objects) ? -2 : -1;
            }
            if (kind == CheckedConversion)
            {
                // A conversion folded from a constructor retains the source
                // type declared by its original call signature.
                if (depth < 1 || !IsScalar(stack[depth - 1]) ||
                    extra != 0 && stack[depth - 1] != extra) return -1;
                stack[depth - 1] = CheckedConversionWasm.Result(operand);
                return depth;
            }
            if (kind == Unary || kind == Narrow || kind == ConvertInteger || kind == ConvertFloat)
            {
                if (depth < 1) return -1;
                int source = stack[depth - 1];
                if (!IsScalar(source)) return -1;
                if (kind == Unary)
                {
                    if (IsFloat(source) && operand != 0x6c) return -1;
                    // Unary native arithmetic preserves word width. In particular,
                    // complementing a known zero no longer proves a null pointer.
                    if (source == NativeZero) stack[depth - 1] = Native;
                    return depth;
                }
                if (kind == ConvertFloat)
                {
                    if (IsNativeInteger(source)) return -2;
                    if (IsFloat(source) && (operand == 0x76 || operand == UnsignedSingle)) return -1;
                    stack[depth - 1] = FloatWasm.Target(operand);
                }
                else
                {
                    if (IsFloat(source) && (operand == 0xd3 || operand == 0xe0)) return -2;
                    stack[depth - 1] = kind == ConvertInteger ?
                        extra == ProvenNativeZero ? NativeZero : IntegerConversionType(operand) : I32;
                }
                return depth;
            }
            if (kind == Dup)
                return depth < 1 ? -1 : Push(stack, allocated, depth, stack[depth - 1],
                    allocated.Length != 0 && allocated[depth - 1] != 0);
            if (kind == Pop) return depth - 1;
            if (kind == Switch) return Match(stack, depth, I32) ? depth - 1 : -1;
            if (kind == CheckedInteger)
            {
                if (depth < 2) return -1;
                int type = stack[depth - 1];
                if (IsNativeInteger(type) || IsNativeInteger(stack[depth - 2]))
                {
                    // Checked native arithmetic (decision 0065) uses the 4-byte wasm32 width,
                    // as on the 32-bit CLR. C# scales stackalloc sizes with mul.ovf.un.
                    if ((!IsNativeInteger(type) && type != I32) ||
                        (!IsNativeInteger(stack[depth - 2]) && stack[depth - 2] != I32)) return -2;
                    stack[depth - 2] = Native;
                    return depth - 1;
                }
                return IsInteger(type) && Match(stack, depth - 1, type) ? depth - 1 : -1;
            }
            if (kind == Binary || kind == Conditional)
            {
                int needed = kind == Binary || (extra != 0 && extra != 0x45) ? 2 : 1;
                if (depth < needed) return -1;
                int type = stack[depth - needed];
                int top = stack[depth - 1];
                if (IsValueType(objects, type) || IsValueType(objects, top) || IsValueLocation(type) || IsValueLocation(top)) return -2;
                if (type == NullPointer || top == NullPointer)
                {
                    if (needed == 1) return depth - 1;
                    if ((type != NullPointer && type != NativeZero) || (top != NullPointer && top != NativeZero))
                        return -2;
                    if (kind == Conditional) return extra == 0x46 || extra == 0x47 ? depth - needed : -2;
                    return operand == 0x46 || operand == 0x4b && top == NativeZero
                        ? Push(stack, allocated, depth - 2, I32) : -2;
                }
                if (IsNativeInteger(type) || IsNativeInteger(top))
                {
                    // CLI comparisons can mix native int and int32. Both
                    // use i32 bits here, including the common ldlen test.
                    if ((!IsNativeInteger(type) && type != I32) || (!IsNativeInteger(top) && top != I32)) return -2;
                    if (kind != Binary) return depth - needed;
                    if (IsComparison(operand)) return Push(stack, allocated, depth - 2, I32);
                    // ECMA-335 Table III.2: native int with int32 or native int yields native
                    // int for arithmetic and bitwise operations, and a shift keeps the type of
                    // its value. Pointer arithmetic (decision 0060) uses this. Both are i32 on
                    // wasm32, so the emitted i32 operation is unchanged.
                    if (operand < 0x6a || operand > 0x76) return -2;
                    if (IsShift(operand) && !IsNativeInteger(type)) return Push(stack, allocated, depth - 2, I32);
                    return Push(stack, allocated, depth - 2, Native);
                }
                if (type == NullValue || top == NullValue || IsReference(type) || IsReference(top))
                {
                    if (needed == 1) return depth - 1;
                    if (!ReferenceComparison(type, top, objects)) return -1;
                    if (kind == Conditional)
                        return extra == 0x46 || extra == 0x47 ? depth - needed : -1;
                    // C# materializes a boolean type test with isinst, ldnull,
                    // cgt.un. Only accept this reference ordering against null.
                    return operand == 0x46 || (operand == 0x4b && top == NullValue)
                        ? Push(stack, allocated, depth - 2, I32) : -1;
                }
                if (IsFloat(type) || IsFloat(top))
                {
                    if (needed != 2 || !IsFloat(type) || !IsFloat(top)) return -1;
                    if (kind == Conditional) return depth - 2;
                    if (!IsComparison(operand) && operand != 0x6f && (operand < 0x6a || operand > 0x6d)) return -1;
                    return Push(stack, allocated, depth - 2, IsComparison(operand) ? I32 : FloatWidth(type, top));
                }
                if (!IsInteger(type)) return -1;
                if (needed == 2 && !Match(stack, depth, kind == Binary && IsShift(operand) ? I32 : type))
                    return -1;
                int remaining = depth - needed;
                return kind == Binary ? Push(stack, allocated, remaining, IsComparison(operand) ? I32 : type) : remaining;
            }
            if (kind == ReadTimestamp || kind == ReadFrequency) return Push(stack, allocated, depth, I64);
            if (kind == NativeConstant) return Push(stack, allocated, depth, Native);
            if (kind == BitCount)
            {
                int argument = BitOperationMembers.ArgumentType(operand);
                bool valid = argument == Native ? depth > 0 && (stack[depth - 1] == I32 || IsNativeInteger(stack[depth - 1]))
                    : Match(stack, depth, argument);
                return valid ? Push(stack, allocated, depth - 1, I32) : -2;
            }
            if (kind == MultiplyHighUInt64)
                return Match(stack, depth, Int64Location) && Match(stack, depth - 1, I64) && Match(stack, depth - 2, I64)
                    ? Push(stack, allocated, depth - 3, I64) : -2;
            if (kind == OverlayValue)
                return Match(stack, depth, extra) ? Push(stack, allocated, depth - 1, operand) : -2;
            if (kind == ArrayDataReference)
                return Match(stack, depth, operand) ? Push(stack, allocated, depth - 1, UnsafeCalls.ElementLocation(operand)) : -2;
            if (kind == OffsetLocation)
                return depth >= 2 && ArrayIndex(stack, depth) && Match(stack, depth - 1, UnsafeCalls.ElementLocation(operand))
                    ? Push(stack, allocated, depth - 2, UnsafeCalls.ElementLocation(operand)) : -2;
            // AreSame (extra 2) and ByteOffset (extra 3, a native int): both arguments must be T's location (operand), or
            // narrow to it. A read-only character location names the same storage as a writable one (#232 G1b:
            // BitmapCharSearchValues.IndexOfAny walks GetReference(ReadOnlySpan<char>) through ref locals).
            if (kind == LocationCompare && extra >= 2)
                return depth >= 2 && SameStorageKind(stack[depth - 1], operand, objects) &&
                    SameStorageKind(stack[depth - 2], operand, objects)
                    ? Push(stack, allocated, depth - 2, extra == 3 ? Native : I32) : -2;
            if (kind == LocationCompare)
                return depth >= 2 && Match(stack, depth, UnsafeCalls.ElementLocation(operand)) &&
                    Match(stack, depth - 1, UnsafeCalls.ElementLocation(operand))
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == NewRankTwo)
                return Match(stack, depth, I32) && Match(stack, depth - 1, I32) ? Push(stack, allocated, depth - 2, operand) : -2;
            if (kind == SetRankTwo)
                return Match(stack, depth, operand == Longs ? I64 : I32) && Match(stack, depth - 1, I32) &&
                    Match(stack, depth - 2, I32) && Match(stack, depth - 3, operand) ? depth - 4 : -2;
            if (kind == GetRankTwo)
                return Match(stack, depth, I32) && Match(stack, depth - 1, I32) && Match(stack, depth - 2, operand)
                    ? Push(stack, allocated, depth - 3, operand == Longs ? I64 : I32) : -2;
            if (kind == PinArray || kind == PinByteSpan)
                return Match(stack, depth, frame[operand]) ? Push(stack, allocated, depth - 1, Native) : -2;
            if (kind == UnpinByteSpan) return depth;
            if (kind == StringChars)
                return Match(stack, depth, String) ? Push(stack, allocated, depth - 1, Chars) : -2;
            if (kind == WrapStringChars)
                return Match(stack, depth, Chars) ? Push(stack, allocated, depth - 1, String) : -2;
            if (kind == SortPrimitiveArray)
                return Match(stack, depth, ArraySortPrimitive.Vector(operand)) ? depth - 1 : -2;
            if (kind == BinarySearchPrimitiveArray)
                return Match(stack, depth - 1, ArrayBinarySearch.Vector(operand)) && Match(stack, depth, ArrayBinarySearch.ValueType(operand))
                    ? Push(stack, allocated, depth - 2, I32) : -2;
            if (kind == NativeSpanFill)
            {
                int arity = PointerSpanFill.Arity(operand), at = depth - arity + 1;
                if (depth < arity || !IsNativeInteger(stack[at - 1]) && stack[at - 1] != I32 || !Match(stack, at + 1, I32)) return -2;
                return arity == 2 || Match(stack, depth, PointerSpanFill.ValueType(operand)) ? depth - arity : -2;
            }
            if (kind == ResizeArrayField)
                return depth >= 2 && Match(stack, depth, I32) &&
                    (ArrayResizeField.Element(extra) != 0 ? Match(stack, depth - 1, PinnedArrays.Vector(ArrayResizeField.Element(extra))) :
                        ArrayResizeField.Vector(objects, extra, stack[depth - 2]) != 0) ? depth - 2 : -2;
            if (kind == FillPrimitiveArray)
            {
                int arity = ArrayFillPrimitive.Arity(operand);
                int at = depth - arity + 1;
                if (!Match(stack, at, ArrayFillPrimitive.Vector(operand)) ||
                    !Match(stack, at + 1, ArrayFillPrimitive.ValueType(operand))) return -2;
                if (arity == 4 && (!Match(stack, at + 2, I32) || !Match(stack, at + 3, I32))) return -2;
                return depth - arity;
            }
            if (kind == PrimitiveBitCast)
                return Match(stack, depth, UnsafeCalls.StackType(operand))
                    ? Push(stack, allocated, depth - 1, UnsafeCalls.StackType(extra)) : -1;
            if (kind == MultiplyDivideUInt64)
                return Match(stack, depth, I64) && Match(stack, depth - 1, I64) && Match(stack, depth - 2, I64)
                    ? Push(stack, allocated, depth - 3, I64) : -1;
            if (kind == GarbageCollectorCall)
            {
                if (operand != GarbageCollectorMembers.KeepAlive) return depth;
                return depth > 0 && (IsReference(stack[depth - 1]) || stack[depth - 1] == NullValue) ? depth - 1 : -2;
            }
            if (kind == NativeMemoryCall)
            {
                // void* and nuint operands are wasm32 native ints; Fill's byte value is an int32.
                int arity = NativeMemoryMembers.Arity(operand);
                if (depth < arity) return -1;
                for (int i = depth - arity; i < depth; i++)
                    if (NativeMemoryMembers.WideOperand(operand, i - depth + arity) ? stack[i] != I64 :
                        stack[i] != I32 && !IsNativeInteger(stack[i])) return -2;
                return NativeMemoryMembers.Returns(operand) ? Push(stack, allocated, depth - arity, Native) : depth - arity;
            }
            if (kind == ExitProcess) return Match(stack, depth, I32) ? depth - 1 : -1;
            if (kind == FailFast) return Match(stack, depth, String) ? depth - 1 : -2;
            if (kind == CharacterCall)
                return Match(stack, depth, I32) ? Push(stack, allocated, depth - 1, I32) : -1;
            if (kind == MathCall)
            {
                // Every mapped overload is T(T) or T(T, T) over one numeric stack type.
                byte type = MathWasm.Type(operand);
                int arity = MathWasm.Arity(operand);
                if (!Match(stack, depth, type) || (arity >= 2 && !Match(stack, depth - 1, type)) ||
                    (arity == 3 && !Match(stack, depth - 2, type))) return -1;
                return Push(stack, allocated, depth - arity, type);
            }
            if (kind == Call || kind == NewObject)
            {
                int count = arities[operand];
                int protectedReceiver = kind == Call ? extra >> 1 : 0;
                if (protectedReceiver != 0 && (depth < count ||
                    !Assignable(stack[depth - count], protectedReceiver, objects))) return -2;
                return CallShape(stack, allocated, depth, signatures, offsets[operand], count, kind == NewObject ? 1 : 0, objects);
            }
            if (kind == ConstructValue)
            {
                // The receiver entry is the addressed location's value, pushed by
                // the lowered ldloca or ldarg.0. The callee returns the replacement,
                // which the emitter stores back to that location.
                int count = arities[operand], offset = offsets[operand];
                int start = depth - count;
                if (start < 0 || frame[extra] != signatures[offset + 1] ||
                    !Assignable(stack[start], signatures[offset + 1], objects)) return -1;
                for (int i = 1; i < count; i++)
                    if (!Assignable(stack[start + i], signatures[offset + 1 + i], objects))
                        return -1;
                return start;
            }
            if (kind == SuppressFinalizer)
                return depth != 0 && Assignable(stack[depth - 1], ObjectReference, objects) ? depth - 1 : -2;
            if (kind == BaseCtor)
                return depth > 0 && stack[depth - 1] >= FirstClass && !IsInterface(objects, stack[depth - 1]) &&
                    !IsValueType(objects, stack[depth - 1]) ? depth - 1 : -1;
            if (kind == StaticFieldAddress) return Push(stack, allocated, depth, Native);
            if (kind == BorrowNativeValue || kind == BorrowConstructorField || kind == BorrowConstructorThis)
                return Push(stack, allocated, depth, ValueLocation(extra));
            if (kind == StaticInt32)
                return StaticInt32Wasm.Action(extra) == StaticInt32Wasm.Write ?
                    Match(stack, depth, StaticInt32Wasm.StackType(extra)) ? depth - 1 : -1 :
                    Push(stack, allocated, depth, StaticInt32Wasm.StackType(extra));
            if (kind == LoadStaticField || kind == LoadNativeStatic) return Push(stack, allocated, depth, StackType(extra));
            if (kind == StoreStaticField || kind == StoreNativeStatic)
                return depth > 0 && Assignable(stack[depth - 1], extra, objects) ? depth - 1 :
                    // Swarm G4 (#232): a box that reaches an interface static only after a join (unverified): unsupported.
                    depth > 0 && BoxedAsInterface(stack[depth - 1], extra, objects) ? -2 : -1;
            if (kind == TakeProjectedFieldAddress)
            {
                int owner = FieldAccess.Owner(extra);
                bool valid = IsValueType(objects, owner) ? Match(stack, depth, ValueLocation(owner)) :
                    depth > 0 && Assignable(stack[depth - 1], owner, objects);
                return valid ? Push(stack, allocated, depth - 1,
                    ValueFieldProjections.DecodeLocation(objects, FieldAccess.Storage(extra))) : -2;
            }
            if (kind == TakeValueFieldAddress)
            {
                if (depth == 0 || !Assignable(stack[depth - 1], FieldAccess.Owner(extra), objects)) return -1;
                return Push(stack, allocated, depth - 1, ValueLocation(FieldAccess.Storage(extra)));
            }
            if (kind == TakeReferenceFieldAddress)
            {
                if (depth == 0 || !Assignable(stack[depth - 1], FieldAccess.Owner(extra), objects)) return -1;
                return Push(stack, allocated, depth - 1, LocationFromIdentity(objects, FieldAccess.Storage(extra)));
            }
            if (kind == LoadConstructorAddress)
                return Push(stack, allocated, depth, ConstructorAddress);
            // A field address that no lowering claimed. Only Stage 143's p->F through a native receiver keeps the raw
            // kind, and the caller handles it before Transition. Anything else, such as `ref uint m = ref _e0;` on a
            // value-type constructor's own receiver (ConstructorAddress, CoreLib's ProbabilisticMap..ctor), has no
            // representation. Falling through would leave the receiver's type on the stack as if it were the field's
            // address, so it is a located -2.
            if (kind == FieldAddress) return -2;
            if (kind == PlatformUnsupported)
                return depth < operand ? -1 : extra == Void ? depth - operand : Push(stack, allocated, depth - operand, extra);
            if (kind == WideOp)
            {
                int arity = WideTuples.Arity(operand), first = depth - arity;
                if (first < 0) return -1;
                for (int i = 0; i < arity; i++)
                    if (stack[first + i] != WideTuples.Input(operand, i)) return -2;
                int result = WideTuples.Result(operand);
                return result == Void ? first : Push(stack, allocated, first, result);
            }
            if (kind == CloneArray)
            {
                // Decision 0195: a reference-element vector (string[], T[] of classes, object[]) clones by
                // copying its references into a new array of the same vector, the CLR's shallow
                // MemberwiseClone. Value-element vectors stay diagnosed: their elements may be cells.
                int array = depth > 0 ? stack[depth - 1] : 0;
                int element = ArrayElementKey(objects, array);
                bool references = element != 0 && IsObjectReference(element) && !IsValueType(objects, element) &&
                    !IsEnumKey(element) && !PeLibrary.GenericScalar.IsScalar(element);
                return depth > 0 && (IsArray(array) || references) ? Push(stack, allocated, depth - 1, ObjectReference) : -2;
            }
            if (kind == SimdOp)
            {
                int arity = SimdVectors.Arity(operand, extra), first = depth - arity;
                if (first < 0) return -1;
                for (int i = 0; i < arity; i++)
                {
                    int expected = SimdVectors.Input(operand, extra, i), actual = stack[first + i];
                    if (expected == Native ? !IsNativeInteger(actual) && actual != I32 : actual != expected) return -2;
                }
                int result = SimdVectors.Result(operand, extra);
                return result == Void ? first : Push(stack, allocated, first, result);
            }
            if (kind == FlatIndex)
                return Match(stack, depth, I32) ? Push(stack, allocated, depth - 1,
                    FlatInlineArrays.Location(FlatInlineArrays.IndexElement(extra))) : -2;
            if (kind == GetField && depth > 0 && FlatInlineArrays.IsLocation(stack[depth - 1]))
                return FlatInlineArrays.Element(stack[depth - 1]) == FieldAccess.Owner(extra)
                    ? Push(stack, allocated, depth - 1, StackType(FieldAccess.Storage(extra))) : -2;
            if (kind == SetField && depth >= 2 && FlatInlineArrays.IsLocation(stack[depth - 2]))
                return FlatInlineArrays.Element(stack[depth - 2]) == FieldAccess.Owner(extra) &&
                    Assignable(stack[depth - 1], FieldAccess.Storage(extra), objects) ? depth - 2 : -2;
            if (kind == GetField || kind == GetReferenceField)
            {
                if (depth == 0) return -1;
                int receiver = stack[depth - 1];
                if (receiver == ConstructorAddress) receiver = frame[0];
                // A read through a managed location loads the location's current snapshot first; an
                // explicit-layout value then reads its overlapping slot (ExplicitValueWasm.LoadSlot).
                // WinForms reads VARIANT's `ref data` this way (ActiveXImpl.get_AmbientBackColor, Stage 645).
                if (IsValueLocation(receiver))
                    receiver = LocatedValue(receiver);
                if (!Assignable(receiver, FieldAccess.Owner(extra), objects)) return -1;
                return Push(stack, allocated, depth - 1, StackType(FieldAccess.Storage(extra)));
            }
            if (kind == ClearInteriorField)
            {
                int owner = FieldAccess.Owner(extra);
                return depth != 0 && (stack[depth - 1] == ValueLocation(owner) ||
                    stack[depth - 1] == ConstructorAddress && frame[0] == owner) ? depth - 1 : -2;
            }
            if (kind == SetField || kind == SetReferenceField)
            {
                if (depth < 2 || !Assignable(stack[depth - 1], FieldAccess.Storage(extra), objects)) return -1;
                int owner = FieldAccess.Owner(extra), receiver = stack[depth - 2];
                // Aggregate stores replace the snapshot at an actual managed
                // location. A value on the stack is only a copy.
                if (!IsValueType(objects, owner)) return Assignable(receiver, owner, objects) ? depth - 2 : -1;
                if (receiver != ValueLocation(owner)) return -1;
                // An explicit-layout value's store rewrites the overlapping slot inside the location's snapshot
                // (ExplicitValueWasm.UpdateAtLocation, Stage 862; Stage 645 diagnosed it before).
                return depth - 2;
            }
            if (kind == UpdateConstructorField)
                return depth >= 2 && stack[depth - 2] == ConstructorAddress &&
                    frame[0] == FieldAccess.Owner(extra) && Assignable(stack[depth - 1], FieldAccess.Storage(extra), objects) ? depth - 2 : -2;
            if (kind == UpdateNestedConstructorField)
                return depth >= 2 && stack[depth - 2] == ConstructorAddress &&
                    Assignable(stack[depth - 1], FieldAccess.Storage(extra), objects) ? depth - 2 : -2;
            if (kind == UpdateValue)
                return depth > 0 && Assignable(stack[depth - 1], FieldAccess.Storage(extra), objects) ? depth - 1 : -1;
            if (kind == NewArray || kind == InitializedArray)
            {
                if (!ArrayIndex(stack, depth)) return -1;
                stack[depth - 1] = operand;
            }
            else if (kind == ArrayLength)
            {
                // Decision 0218: Array.Length / Array.Rank also read a System.Array-typed value.
                bool member = ArrayValues.IsMember(operand);
                if (depth < 1 || (stack[depth - 1] != NullValue && !IsArray(stack[depth - 1]) &&
                    ArrayElement(objects, stack[depth - 1]) == 0 && !(member && IsArrayBase(objects, stack[depth - 1])))) return -1;
                stack[depth - 1] = operand == I32 || member ? I32 : Native;
            }
            else if (kind == ArrayGet)
            {
                if (extra != 0)
                    return depth >= 2 && ArrayIndex(stack, depth) && Match(stack, depth - 1, operand)
                        ? Push(stack, allocated, depth - 2, extra) : -1;
                if (operand == 0x9a)
                {
                    if (depth < 2 || !ArrayIndex(stack, depth)) return -1;
                    int arrayType = stack[depth - 2], element = ArrayElement(objects, arrayType);
                    if (element == 0 || IsValueType(objects, element) || IsEnumArray(objects, arrayType)) return -2;
                    return Push(stack, allocated, depth - 2, element);
                }
                byte array = ArrayLoadType(operand);
                if (depth < 2 || !ArrayIndex(stack, depth) ||
                    (!Match(stack, depth - 1, array) && EnumArrayStorage(objects, stack[depth - 2]) != array)) return -1;
                stack[depth - 2] = ArrayValueType(array);
                return depth - 1;
            }
            else if (kind == ArraySet)
            {
                if (extra != 0)
                    return depth >= 3 && ArrayIndex(stack, depth - 1) && Match(stack, depth - 2, operand) &&
                        Assignable(stack[depth - 1], extra, objects) ? depth - 3 : -1;
                if (operand == 0xa2)
                {
                    if (depth < 3 || !ArrayIndex(stack, depth - 1)) return -1;
                    int arrayType = stack[depth - 3], element = ArrayElement(objects, arrayType);
                    if (element == 0 || IsValueType(objects, element) || IsEnumArray(objects, arrayType)) return -2;
                    return Assignable(stack[depth - 1], element, objects) ? depth - 3 : -1;
                }
                byte array = ArrayStoreType(operand);
                if (depth < 3 || !Assignable(stack[depth - 1], ArrayValueType(array), objects) ||
                    !ArrayIndex(stack, depth - 1) ||
                    (!Match(stack, depth - 2, array) && EnumArrayStorage(objects, stack[depth - 3]) != array))
                    return -1;
                return depth - 3;
            }
            return depth;
        }

        // The CLI stack type of ldind.*: small integers widen to int32.
        internal static int IndirectType(int opcode) =>
            opcode == 0x4c ? I64 : opcode == 0x4d ? Native : opcode == 0x4e ? F32 : opcode == 0x4f ? F64 : I32;

        // stind.* stores the low bits of an int32 for i1/i2/i4, a native int for
        // stind.i (int32 converts implicitly on wasm32), and either float width for r4/r8.
        private static bool IndirectValue(int opcode, int value) =>
            opcode == 0x55 ? value == I64 :
            opcode == 0x56 || opcode == 0x57 ? value == F32 || value == F64 :
            opcode == 0xdf ? IsNativeInteger(value) || value == I32 :
            value == I32;

        // A location argument of Unsafe.AreSame/ByteOffset over `operand`: assignable to it, or the read-only form of a
        // character location (the same (owner, index) carrier).
        private static bool SameStorageKind(int argument, int operand, int[] objects) =>
            Assignable(argument, operand, objects) || operand == CharacterLocation && argument == ReadOnlyCharacterLocation;

        private static bool Match(int[] stack, int depth, int type) =>
            depth > 0 && (stack[depth - 1] == type || stack[depth - 1] == NullValue && IsReference(type));

        private static bool ArrayIndex(int[] stack, int depth) =>
            depth > 0 && (stack[depth - 1] == I32 || IsNativeInteger(stack[depth - 1]));

        private static int Push(int[] stack, byte[] allocated, int depth, int type, bool fresh = false)
        {
            if (depth >= stack.Length) return -1;
            stack[depth] = type;
            if (allocated.Length != 0) allocated[depth] = fresh ? (byte)1 : (byte)0;
            return depth + 1;
        }

        // The nearest proper base class of `left` that `right` is assignable to, or 0. Interfaces
        // and non-class types have no class chain to merge along.
        private static int CommonBaseClass(int[] objects, int left, int right)
        {
            if (left < FirstClass || right < FirstClass || IsInterface(objects, left) || IsInterface(objects, right))
                return 0;
            for (int type = Parent(objects, left); type >= FirstClass; type = Parent(objects, type))
                if (Assignable(right, type, objects)) return type;
            return 0;
        }

        private static int Edge(int pc, int count, int maximum, int[] stack, int[] depths,
            int[] states, int[] pending, int head, int[] objects, byte[] allocated, byte[] allocatedStates)
        {
            if (pc >= depths.Length) return -1;
            int offset = pc * maximum;
            bool changed = depths[pc] == 0;
            if (changed)
            {
                depths[pc] = count + 1;
                for (int i = 0; i < count; i++)
                {
                    states[offset + i] = stack[i];
                    if (allocated.Length != 0) allocatedStates[offset + i] = allocated[i];
                }
            }
            else
            {
                if (depths[pc] != count + 1) return -1;
                for (int i = 0; i < count; i++)
                {
                    int current = states[offset + i], incoming = stack[i];
                    // The bit survives only if every incoming path proves the
                    // same class. A lost proof requeues downstream consumers.
                    if (allocated.Length != 0 && allocatedStates[offset + i] != 0 &&
                        (allocated[i] == 0 || current != incoming))
                    {
                        allocatedStates[offset + i] = 0;
                        changed = true;
                    }
                    if (current != incoming && (IsValueType(objects, current) || IsValueType(objects, incoming))) return -1;
                    if (current == incoming || incoming == NullValue && IsReference(current) ||
                        incoming == NativeZero && (current == Native || current == NullPointer)) continue;
                    bool replacesPlaceholder = current == NullValue && IsReference(incoming) ||
                        current == NativeZero && (incoming == Native || incoming == NullPointer);
                    if (!replacesPlaceholder)
                    {
                        // Keep an already wider reference, or requeue the consumer
                        // if the new predecessor widens its verified input.
                        if (!IsReference(current) || !IsReference(incoming)) return -1;
                        if (Assignable(incoming, current, objects)) continue;
                        // Sibling classes (`c ? new A() : new B()`) merge to their closest common
                        // base class (ECMA-335 III.1.8.1.3), the type consumers then verify against.
                        if (!Assignable(current, incoming, objects))
                        {
                            incoming = CommonBaseClass(objects, current, incoming);
                            if (incoming == 0) return -1;
                        }
                    }
                    states[offset + i] = incoming;
                    changed = true;
                }
            }
            if (!changed || pending[pc] != 0) return head;
            pending[pc] = head + 1;
            return pc + 1;
        }
    }
}
