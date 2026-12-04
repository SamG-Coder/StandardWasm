using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    internal static class BundleSignatures
    {
        // Compares the custom modifiers (CMOD_REQD 0x1f, CMOD_OPT 0x20) at caller[left] and target[right]:
        // the same kinds in the same order, naming types with the same namespace and name (a modifier
        // type such as IsExternalInit need not be in the bundle). Returns the target position after
        // them, with next[0] the caller position, or 0 for a mismatch, or -1 for a malformed blob.
        private static int MatchModifiers(byte[] caller, int[] callerLayout, int[] callerHeaps,
            byte[] target, int[] targetLayout, int[] targetHeaps, int left, int leftEnd, int right, int rightEnd, int[] next)
        {
            while (left < leftEnd && (caller[left] == 0x1f || caller[left] == 0x20))
            {
                if (right >= rightEnd || target[right] != caller[left]) return 0;
                int leftToken = CompressedUnsigned(caller, left + 1, leftEnd, next);
                if (leftToken < 0) return -1;
                left = next[0];
                int rightToken = CompressedUnsigned(target, right + 1, rightEnd, next);
                if (rightToken < 0) return 0;
                right = next[0];
                if (!SameTypeName(caller, callerLayout, callerHeaps, leftToken, target, targetLayout, targetHeaps, rightToken))
                    return 0;
            }
            if (right < rightEnd && (target[right] == 0x1f || target[right] == 0x20)) return 0;
            next[0] = left;
            return right;
        }

        // Whether two TypeDefOrRef coded indices name a type with the same namespace and name.
        private static bool SameTypeName(byte[] leftImage, int[] leftLayout, int[] leftHeaps, int leftToken,
            byte[] rightImage, int[] rightLayout, int[] rightHeaps, int rightToken)
        {
            var leftNames = new int[2];
            var rightNames = new int[2];
            return TypeNames(leftImage, leftLayout, leftHeaps, leftToken, leftNames) &&
                TypeNames(rightImage, rightLayout, rightHeaps, rightToken, rightNames) &&
                SameString(leftImage, leftHeaps, leftNames[0], rightImage, rightHeaps, rightNames[0]) &&
                SameString(leftImage, leftHeaps, leftNames[1], rightImage, rightHeaps, rightNames[1]);
        }

        // names[0] = name, names[1] = namespace (#Strings indexes) of a TypeDef or TypeRef coded index.
        private static bool TypeNames(byte[] image, int[] layout, int[] heaps, int coded, int[] names)
        {
            int row = coded >> 2;
            if ((coded & 3) == 0) return ObjectLayouts.TypeDefinitionNames(image, heaps, layout, row, names) >= 0;
            if ((coded & 3) != 1) return false;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadType(image, heaps, layout, row, reference) < 0) return false;
            names[0] = reference[2];
            names[1] = reference[3];
            return true;
        }

        private static bool SameString(byte[] leftImage, int[] leftHeaps, int leftIndex, byte[] rightImage, int[] rightHeaps, int rightIndex)
        {
            if (leftIndex < 0 || leftIndex >= leftHeaps[3] || rightIndex < 0 || rightIndex >= rightHeaps[3]) return false;
            int a = leftHeaps[2] + leftIndex, b = rightHeaps[2] + rightIndex;
            int aEnd = leftHeaps[2] + leftHeaps[3], bEnd = rightHeaps[2] + rightHeaps[3];
            for (; a < aEnd && b < bEnd; a++, b++)
            {
                if (leftImage[a] != rightImage[b]) return false;
                if (leftImage[a] == 0) return true;
            }
            return false;
        }

        // A function-pointer method signature (after ELEMENT_TYPE_FNPTR) at caller[left] and target[right]: the same
        // calling convention and parameter count, then each return and parameter type matched by element:
        // - primitives and native words are equal bytes;
        // - pointers and byrefs compare their element types;
        // - class and valuetype tokens resolve to the same bundle definition;
        // - custom modifiers name the same types (MatchModifiers).
        // Generic instances, arrays and nested function pointers stay unmatched (0). Returns the target position after
        // the signature, with next[0] the caller position, 0 for a mismatch or a negative status.
        private static int MatchFunctionPointer(BundleImages bundle,
            byte[] caller, int[] callerLayout, int[] callerHeaps, int callerOwner,
            byte[] target, int[] targetLayout, int[] targetHeaps, int targetOwner,
            int left, int leftEnd, int right, int rightEnd, int[] next, int depth)
        {
            if (depth > 4 || left >= leftEnd || right >= rightEnd) return 0;
            if (caller[left] != target[right] || (caller[left] & 0x30) != 0) return 0; // no generic or HASTHIS conventions
            int count = CompressedUnsigned(caller, left + 1, leftEnd, next);
            if (count < 0) return -1;
            left = next[0];
            int other = CompressedUnsigned(target, right + 1, rightEnd, next);
            if (other != count) return 0;
            right = next[0];
            var leftClass = new int[2];
            var rightClass = new int[2];
            for (int i = 0; i <= count; i++)
            {
                int matched = MatchFunctionPointerType(bundle, caller, callerLayout, callerHeaps, callerOwner,
                    target, targetLayout, targetHeaps, targetOwner, left, leftEnd, right, rightEnd, next, leftClass, rightClass);
                if (matched <= 0) return matched;
                left = next[0];
                right = matched;
            }
            next[0] = left;
            return right;
        }

        private static int MatchFunctionPointerType(BundleImages bundle,
            byte[] caller, int[] callerLayout, int[] callerHeaps, int callerOwner,
            byte[] target, int[] targetLayout, int[] targetHeaps, int targetOwner,
            int left, int leftEnd, int right, int rightEnd, int[] next, int[] leftClass, int[] rightClass)
        {
            int modifiers = MatchModifiers(caller, callerLayout, callerHeaps, target, targetLayout, targetHeaps,
                left, leftEnd, right, rightEnd, next);
            if (modifiers <= 0) return modifiers;
            left = next[0];
            right = modifiers;
            if (left >= leftEnd || right >= rightEnd) return 0;
            int element = caller[left++], other = target[right++];
            if (element != other) return 0;
            if (element >= 1 && element <= 0x0e || NativeStorage.IsIntegerElement(element) || element == 0x1c)
            {
                next[0] = left;
                return right;
            }
            if (element == 0x0f || element == 0x10)
                return MatchFunctionPointerType(bundle, caller, callerLayout, callerHeaps, callerOwner,
                    target, targetLayout, targetHeaps, targetOwner, left, leftEnd, right, rightEnd, next, leftClass, rightClass);
            if (element != 0x11 && element != 0x12) return 0;
            int leftToken = CompressedUnsigned(caller, left, leftEnd, next);
            if (leftToken < 0) return -1;
            left = next[0];
            int rightToken = CompressedUnsigned(target, right, rightEnd, next);
            if (rightToken < 0) return 0;
            right = next[0];
            int status = AssemblyBundle.ClassIdentity(bundle, caller, callerLayout, callerHeaps, callerOwner, leftToken, leftClass);
            if (status < 0) return status;
            status = AssemblyBundle.ClassIdentity(bundle, target, targetLayout, targetHeaps, targetOwner, rightToken, rightClass);
            if (status < 0 || leftClass[0] != rightClass[0] || leftClass[1] != rightClass[1]) return 0;
            next[0] = left;
            return right;
        }

        internal static int Match(BundleImages bundle,
            byte[] caller, int[] callerLayout, int[] callerHeaps, int callerOwner, int callerSignature,
            byte[] target, int[] targetLayout, int[] targetHeaps, int targetOwner, int targetSignature, bool field, int[] objects, int context = 0,
            int implementationContext = -1)
        {
            var next = new int[1];
            int left = Start(caller, callerHeaps, callerSignature, next, field);
            if (left < 0) return left;
            int leftEnd = next[0];
            int right = Start(target, targetHeaps, targetSignature, next, field);
            if (right < 0) return 0;
            int rightEnd = next[0];
            if (caller[left - 1] != target[right - 1]) return 0;

            // A field has exactly one type, without a parameter count.
            int count = 0;
            if (field)
            {
                next[0] = left;
                int leftModifier = ObjectLayouts.ReadFieldModifier(caller, callerHeaps, callerLayout, next, leftEnd);
                if (leftModifier < 0) return leftModifier;
                left = next[0];
                next[0] = right;
                int rightModifier = ObjectLayouts.ReadFieldModifier(target, targetHeaps, targetLayout, next, rightEnd);
                if (leftModifier != rightModifier) return 0;
                right = next[0];
            }
            else
            {
                count = CompressedUnsigned(caller, left, leftEnd, next);
                left = next[0];
                int candidateCount = CompressedUnsigned(target, right, rightEnd, next);
                right = next[0];
                if (count < 0 || count >= leftEnd - left) return -1;
                if (count != candidateCount || count >= rightEnd - right) return 0;
            }

            int targetContext = implementationContext >= 0 ? implementationContext : context;
            var leftClass = new int[2];
            var rightClass = new int[2];
            for (int i = 0; i <= count; i++)
            {
                // ECMA-335 II.23.2.7: custom modifiers before a return or parameter type are part of the
                // signature's identity (an init accessor's `modreq(IsExternalInit) void`). Compare them
                // pairwise; skipping them misaligned the rest and reported the method as missing (-6).
                int modifiers = MatchModifiers(caller, callerLayout, callerHeaps, target, targetLayout, targetHeaps,
                    left, leftEnd, right, rightEnd, next);
                if (modifiers <= 0) return modifiers;
                left = next[0];
                right = modifiers;
                if (left >= leftEnd || right >= rightEnd) return 0;
                // Custom modifiers (modreq 0x1f, modopt 0x20) are part of a method's signature for
                // override and member matching (ECMA-335 II.7.1.1): both sides must carry the same
                // modifiers, in order, naming the same resolved type. `in T` on a virtual method is
                // `modreq(InAttribute) T&` in the slot and in every override.
                while (caller[left] == 0x1f || caller[left] == 0x20 || target[right] == 0x1f || target[right] == 0x20)
                {
                    if (caller[left] != target[right]) return 0;
                    int leftModifier = CompressedUnsigned(caller, left + 1, leftEnd, next);
                    if (leftModifier < 0) return -1;
                    left = next[0];
                    int rightModifier = CompressedUnsigned(target, right + 1, rightEnd, next);
                    if (rightModifier < 0) return 0;
                    right = next[0];
                    int status = AssemblyBundle.ClassIdentity(bundle, caller, callerLayout, callerHeaps,
                        callerOwner, leftModifier, leftClass);
                    if (status < 0) return status;
                    status = AssemblyBundle.ClassIdentity(bundle, target, targetLayout, targetHeaps,
                        targetOwner, rightModifier, rightClass);
                    if (status < 0 || leftClass[0] != rightClass[0] || leftClass[1] != rightClass[1]) return 0;
                    if (left >= leftEnd || right >= rightEnd) return 0;
                }
                int element = caller[left++];
                int other = target[right++];
                if (implementationContext >= 0 && (element == 0x13 || other == 0x13))
                {
                    if (element == 1 || other == 1) return 0;
                    // A closed interface slot can substitute VAR differently
                    // from the implementing class, or match a concrete type.
                    next[0] = left - 1;
                    int leftType = ManagedReferenceSignatures.Read(bundle, caller, callerLayout, callerHeaps,
                        callerOwner, next, leftEnd, context, objects, 0);
                    left = next[0];
                    next[0] = right - 1;
                    int rightType = ManagedReferenceSignatures.Read(bundle, target, targetLayout, targetHeaps,
                        targetOwner, next, rightEnd, targetContext, objects, 0);
                    right = next[0];
                    if (leftType < 0) return leftType;
                    if (rightType < 0 || leftType != rightType) return 0;
                    continue;
                }
                if (element != other)
                {
                    if (element == 0x12 && other == 0x1c)
                    {
                        int token = CompressedUnsigned(caller, left, leftEnd, next);
                        left = next[0];
                        int status = ObjectIdentity(bundle, caller, callerLayout, callerHeaps,
                            callerOwner, token, leftClass);
                        if (status <= 0) return status;
                    }
                    else if (element == 0x1c && other == 0x12)
                    {
                        int token = CompressedUnsigned(target, right, rightEnd, next);
                        right = next[0];
                        int status = ObjectIdentity(bundle, target, targetLayout, targetHeaps,
                            targetOwner, token, rightClass);
                        if (status <= 0) return status;
                    }
                    else return 0;
                    continue;
                }
                if (element == 0x12 || element == 0x11)
                {
                    int leftToken = CompressedUnsigned(caller, left, leftEnd, next);
                    left = next[0];
                    int rightToken = CompressedUnsigned(target, right, rightEnd, next);
                    right = next[0];

                    // Platform EventArgs and EventHandler are compiler-owned and
                    // named by identity through any platform assembly (System.Runtime,
                    // netstandard, CoreLib), which need not be bundled.
                    int leftPlatform = element == 0x12 ? EventMetadata.Reference(caller, callerHeaps, callerLayout, leftToken) : 0;
                    int rightPlatform = element == 0x12 ? EventMetadata.Reference(target, targetHeaps, targetLayout, rightToken) : 0;
                    if (leftPlatform != 0 || rightPlatform != 0)
                    {
                        if (leftPlatform != rightPlatform) return 0;
                        continue;
                    }
                    if (!field)
                    {
                        int leftRuntime = RuntimeTypeMetadata.Storage(caller, callerHeaps, callerLayout, leftToken, element == 0x11);
                        int rightRuntime = RuntimeTypeMetadata.Storage(target, targetHeaps, targetLayout, rightToken, element == 0x11);
                        // When one side is a TypeDef, use the ordinary nominal binder.
                        if (leftRuntime != 0 && rightRuntime != 0)
                        {
                            if (leftRuntime != rightRuntime) return 0;
                            continue;
                        }
                    }

                    // Local coded indices can differ even when the classes are
                    // identical. Match the resolved assembly and TypeDef row.
                    int status = AssemblyBundle.ClassIdentity(bundle, caller, callerLayout,
                        callerHeaps, callerOwner, leftToken, leftClass);
                    if (status < 0) return status;
                    status = AssemblyBundle.ClassIdentity(bundle, target, targetLayout,
                        targetHeaps, targetOwner, rightToken, rightClass);
                    if (status < 0 || leftClass[0] != rightClass[0] || leftClass[1] != rightClass[1])
                        return 0;
                }
                else if (element == 0x1d)
                {
                    // Exact element encodings distinguish signed and unsigned arrays.
                    if (left >= leftEnd || right >= rightEnd) return 0;
                    if (ArrayTypeRefs.Storage(caller[left]) != 0 && ArrayTypeRefs.Storage(target[right]) != 0)
                    {
                        if (caller[left++] != target[right++]) return 0;
                        continue;
                    }
                    int match = MatchReference(bundle, caller, callerLayout, callerHeaps, callerOwner,
                        target, targetLayout, targetHeaps, targetOwner, left - 1, leftEnd, right - 1, rightEnd, objects, next, context, targetContext);
                    if (match <= 0) return match;
                    left = next[0];
                    right = match;
                }
                else if (element == 0x15 || element == 0x13 && context != 0)
                {
                    int match = MatchReference(bundle, caller, callerLayout, callerHeaps, callerOwner,
                        target, targetLayout, targetHeaps, targetOwner, left - 1, leftEnd, right - 1, rightEnd, objects, next, context, targetContext);
                    if (match <= 0) return match;
                    left = next[0];
                    right = match;
                }
                else if (element == 0x10 && !field)
                {
                    if (left >= leftEnd || right >= rightEnd || caller[left] != target[right]) return 0;
                    int byRefElement = caller[left];
                    if (byRefElement == 0x13 || byRefElement == 0x1e)
                    {
                        // Preserve overload identity even when two variables substitute the same type.
                        int leftIndex = CompressedUnsigned(caller, left + 1, leftEnd, next);
                        int rightIndex = CompressedUnsigned(target, right + 1, rightEnd, next);
                        if (leftIndex < 0) return -1;
                        if (leftIndex != rightIndex) return 0;
                    }
                    next[0] = left;
                    int leftType = ManagedReferenceSignatures.ReadLocation(bundle, caller, callerLayout, callerHeaps,
                        callerOwner, next, leftEnd, context, objects);
                    left = next[0];
                    next[0] = right;
                    int rightType = ManagedReferenceSignatures.ReadLocation(bundle, target, targetLayout, targetHeaps,
                        targetOwner, next, rightEnd, targetContext, objects);
                    if (leftType == -1) return -1;
                    if (leftType < 0 || leftType != rightType) return 0;
                    right = next[0];
                }
                else if (element == 0x1b)
                {
                    if (other != 0x1b) return 0;
                    // Decision 0078: a function-pointer type matches when both signatures are
                    // token free and byte-identical (primitives, generic parameters, pointers).
                    int leftAfter = SignatureExtents.TokenFreeMethod(caller, left, leftEnd);
                    int rightAfter = SignatureExtents.TokenFreeMethod(target, right, rightEnd);
                    if (leftAfter >= 0 && rightAfter >= 0)
                    {
                        if (leftAfter - left != rightAfter - right) return 0;
                        for (int b = 0; b < leftAfter - left; b++)
                            if (caller[left + b] != target[right + b]) return 0;
                        left = leftAfter;
                        right = rightAfter;
                    }
                    else
                    {
                        // Lane C3b (Stage 638): CsWin32's WNDCLASSW.lpfnWndProc is
                        // `delegate* unmanaged[Stdcall]<HWND, uint, WPARAM, LPARAM, LRESULT>`, whose types are tokens
                        // each assembly encodes itself. Compare it structurally instead.
                        int matched = MatchFunctionPointer(bundle, caller, callerLayout, callerHeaps, callerOwner,
                            target, targetLayout, targetHeaps, targetOwner, left, leftEnd, right, rightEnd, next, 0);
                        if (matched <= 0) return matched;
                        left = next[0];
                        right = matched;
                    }
                }
                else if (element == PointerStorage.Element)
                {
                    int match = PointerSignatures.Match(bundle, caller, callerLayout, callerHeaps,
                        callerOwner, target, targetLayout, targetHeaps, targetOwner, left, leftEnd, right, rightEnd,
                        leftClass, rightClass, next, objects, context, targetContext);
                    if (match <= 0) return match;
                    left = next[0];
                    right = match;
                }
                else if ((element < 1 || element > 0x0e) && !NativeStorage.IsIntegerElement(element) && element != 0x1c)
                    return 0;
            }
            return left == leftEnd && right == rightEnd ? 1 : 0;
        }

        private static int MatchReference(BundleImages bundle, byte[] caller, int[] callerLayout,
            int[] callerHeaps, int callerOwner, byte[] target, int[] targetLayout, int[] targetHeaps, int targetOwner,
            int left, int leftEnd, int right, int rightEnd, int[] objects, int[] next, int context, int targetContext)
        {
            int leftStart = left, rightStart = right;
            next[0] = left;
            int leftType = ManagedReferenceSignatures.Read(bundle, caller, callerLayout, callerHeaps,
                callerOwner, next, leftEnd, context, objects, 0);
            if (leftType < 0) return leftType;
            left = next[0];
            next[0] = right;
            int rightType = ManagedReferenceSignatures.Read(bundle, target, targetLayout, targetHeaps,
                targetOwner, next, rightEnd, targetContext, objects, 0);
            right = next[0];
            next[0] = left;
            if (leftType != rightType) return 0;
            // Decision 0222's StructByteSpan is one key for ReadOnlySpan<T> of every blittable struct T, so the key alone does
            // not tell ReadOnlySpan<Point> from ReadOnlySpan<PointF> (Graphics.DrawLines' overloads, #232: a -5 ambiguity in
            // ToolStrip.PaintInsertionMark). Such spans match only when their element classes are the same TypeDef.
            if (leftType == SignatureTypes.StructByteSpan)
            {
                int element = SameSpanElement(bundle, caller, callerLayout, callerHeaps, callerOwner, leftStart, left,
                    target, targetLayout, targetHeaps, targetOwner, rightStart, right);
                if (element <= 0) return element;
            }

            // Layout canonicalizes named primitives. Member linkage still
            // requires the primitive spelling used by the definition.
            if (!SamePrimitiveEncoding(caller, target, leftStart, left, rightStart, right)) return 0;
            return right;
        }

        // GENERICINST VALUETYPE <span> 1 (VALUETYPE <element>) on both sides: 1 when both elements are the same class (resolved
        // assembly and TypeDef row), 0 when they differ or either is not a plain value-type token, or a negative status.
        private static int SameSpanElement(BundleImages bundle, byte[] caller, int[] callerLayout, int[] callerHeaps, int callerOwner,
            int left, int leftEnd, byte[] target, int[] targetLayout, int[] targetHeaps, int targetOwner, int right, int rightEnd)
        {
            int leftToken = SpanElementToken(caller, left, leftEnd), rightToken = SpanElementToken(target, right, rightEnd);
            if (leftToken <= 0 || rightToken <= 0) return 0;
            var leftClass = new int[2];
            var rightClass = new int[2];
            int status = AssemblyBundle.ClassIdentity(bundle, caller, callerLayout, callerHeaps, callerOwner, leftToken, leftClass);
            if (status < 0) return status;
            status = AssemblyBundle.ClassIdentity(bundle, target, targetLayout, targetHeaps, targetOwner, rightToken, rightClass);
            if (status < 0) return status;
            return leftClass[0] == rightClass[0] && leftClass[1] == rightClass[1] ? 1 : 0;
        }

        // The TypeDefOrRef coded index of the element in `GENERICINST VALUETYPE <type> 1 VALUETYPE <element>`, or 0.
        private static int SpanElementToken(byte[] image, int at, int end)
        {
            var cursor = new int[1];
            if (end - at < 5 || image[at] != 0x15 || image[at + 1] != 0x11) return 0;
            if (CompressedUnsigned(image, at + 2, end, cursor) <= 0) return 0;
            if (CompressedUnsigned(image, cursor[0], end, cursor) != 1 || cursor[0] >= end || image[cursor[0]] != 0x11) return 0;
            int token = CompressedUnsigned(image, cursor[0] + 1, end, cursor);
            return token > 0 ? token : 0;
        }

        private static bool SamePrimitiveEncoding(byte[] left, byte[] right, int l, int leftEnd, int r, int rightEnd)
        {
            var cursor = new int[1];
            while (l < leftEnd && r < rightEnd)
            {
                int a = left[l++], b = right[r++];
                // Swarm G4 (#232): a generic parameter (VAR or MVAR) stands for a whole type on the other side, as when an
                // override names Base<string, ValueTuple<string,int>>.Entry where the declaration says Entry<!0,!1>
                // (WinForms' RefCountedCache<,,>.IsMatch in FontCache). The resolved types already compared equal, so the
                // substituted subtree has no spelling of its own to check: skip it whole instead of node by node.
                if (IsGenericParameter(a) != IsGenericParameter(b))
                {
                    l = IsGenericParameter(a) ? NextTypeNode(left, l, leftEnd, a, cursor) : SkipType(left, l - 1, leftEnd, cursor, 16);
                    r = IsGenericParameter(b) ? NextTypeNode(right, r, rightEnd, b, cursor) : SkipType(right, r - 1, rightEnd, cursor, 16);
                    if (l < 0 || r < 0) return false;
                    continue;
                }
                if ((a == 0x11 && GenericScalar.Key(b) != 0) || (b == 0x11 && GenericScalar.Key(a) != 0))
                    return false;
                l = NextTypeNode(left, l, leftEnd, a, cursor);
                r = NextTypeNode(right, r, rightEnd, b, cursor);
            }
            return l == leftEnd && r == rightEnd;
        }

        private static bool IsGenericParameter(int kind) => kind == 0x13 || kind == 0x1e;

        // The end of the complete type encoded at `at`, or -1 for an encoding this walk does not model (which then keeps
        // the comparison strict). The signature reader already validated tokens and counts.
        private static int SkipType(byte[] image, int at, int end, int[] cursor, int depth)
        {
            if (depth == 0 || at >= end) return -1;
            int kind = image[at++];
            if (kind >= 0x01 && kind <= 0x0e || kind == 0x16 || kind == 0x18 || kind == 0x19 || kind == 0x1c) return at;
            if (kind == 0x11 || kind == 0x12 || kind == 0x13 || kind == 0x1e)
            {
                if (CompressedUnsigned(image, at, end, cursor) < 0) return -1;
                return cursor[0];
            }
            if (kind == 0x1d || kind == 0x0f || kind == 0x10 || kind == 0x45) return SkipType(image, at, end, cursor, depth - 1);
            if (kind == 0x15)
            {
                at = SkipType(image, at, end, cursor, depth - 1); // CLASS or VALUETYPE and its TypeDefOrRef
                if (at < 0) return -1;
                int count = CompressedUnsigned(image, at, end, cursor);
                if (count < 0) return -1;
                at = cursor[0];
                for (int i = 0; i < count && at >= 0; i++) at = SkipType(image, at, end, cursor, depth - 1);
                return at;
            }
            return -1;
        }

        private static int NextTypeNode(byte[] image, int at, int end, int kind, int[] cursor)
        {
            // The signature reader already validated these tokens and counts.
            if (kind == 0x15)
            {
                CompressedUnsigned(image, at + 1, end, cursor); // Declaring TypeDefOrRef.
                CompressedUnsigned(image, cursor[0], end, cursor); // Argument count.
                return cursor[0];
            }
            if (kind == 0x11 || kind == 0x12 || kind == 0x13)
            {
                CompressedUnsigned(image, at, end, cursor);
                return cursor[0];
            }
            return at;
        }

        private static int ObjectIdentity(BundleImages bundle, byte[] image,
            int[] layout, int[] heaps, int owner, int coded, int[] symbol)
        {
            int status = AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, coded, symbol);
            if (status < 0) return status;
            return symbol[0] == AssemblyBundle.ObjectOwner ? 1 : 0;
        }

        // Whether a field signature's type, after any custom modifiers, is a managed byref (`ref T`,
        // ELEMENT_TYPE_BYREF 0x10). The compiler has no representation for byref fields.
        internal static bool IsByRefField(byte[] image, int[] heaps, int index)
        {
            var next = new int[1];
            int at = Start(image, heaps, index, next, true);
            if (at < 0) return false;
            int end = next[0];
            while (at < end && (image[at] == 0x1f || image[at] == 0x20))
            {
                if (CompressedUnsigned(image, at + 1, end, next) < 0) return false;
                at = next[0];
            }
            return at < end && image[at] == 0x10;
        }

        private static int Start(byte[] image, int[] heaps, int index, int[] next, bool field)
        {
            if (index < 1 || index >= heaps[1]) return -1;
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + index, limit, next);
            int first = next[0];
            // Ordinary methods use default calling convention with optional
            // implicit this. The receiver is outside the parameter list.
            if (size < (field ? 2 : 3) || size > limit - first) return -1;
            if (field ? image[first] != 6 : (image[first] & ~0x20) != 0) return -1;
            next[0] = first + size;
            return first + 1;
        }
    }
}
