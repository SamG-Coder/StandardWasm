using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Lane C2 (#329): CsWin32's pointer-word conversions, such as
    //   public static implicit operator PWSTR(char* value) => new PWSTR(value);
    //   internal PWSTR(char* value) => this.Value = value;
    // A read-only pin's pointer may pass through one on its way to a native input (WinForms'
    // PInvoke.DrawTextEx(HDC, ReadOnlySpan<char>, ...) wraps its pinned text as PWSTR). The conversion
    // only stores the address in the struct's one char* field, and decision 0107 passes that struct to a
    // P/Invoke as the same address word, so the pointer neither escapes nor is written through on the way.
    // Only these exact bodies are accepted; any other conversion keeps the -2.
    internal static class PointerWordWraps
    {
        internal sealed class Scope
        {
            internal readonly BundleImages Bundle;
            internal readonly int Owner, Context, CallerType, Parameters;
            internal readonly int[] Objects;
            // Output of NativeInputPins: the CharacterSpanPinWasm guard a native input requires, or 0.
            internal int Guard;
            // Output of NativeInputPins (lane D, Stage 894): the pointer reaches a NUL-terminated input, so the pin copies
            // to the end of the view's owner.
            internal bool Terminated;

            internal Scope(BundleImages bundle, int owner, int context, int callerType, int[] objects, int parameters)
            {
                Bundle = bundle;
                Owner = owner;
                Context = context;
                CallerType = callerType;
                Objects = objects;
                Parameters = parameters;
            }
        }

        // `call` (MethodDef) or MemberRef `call` to `static valuetype W op_Implicit(char*)` that is exactly
        // `ldarg.0; newobj W::.ctor(char*); ret`, whose constructor is `ldarg.0; ldarg.1; stfld W::F; ret` and F is W's
        // only instance field, a char*.
        internal static bool IsCharacterWrap(Scope scope, byte[] image, int[] layout, int[] heaps, bool reference, int operand)
        {
            if (scope == null || scope.Bundle == null) return false;
            int owner = scope.Owner, row = operand;
            if (reference)
            {
                var symbol = new int[7];
                if (scope.CallerType < 1 || AssemblyBundle.Resolve(scope.Bundle, image, layout, heaps, owner, operand, 0x28, false,
                    scope.Objects, symbol, scope.Context, scope.CallerType) < 0) return false;
                owner = symbol[0];
                row = symbol[1];
            }
            byte[] target = scope.Bundle.Get(owner);
            if (target == null) return false;
            var targetLayout = new int[4];
            var targetHeaps = new int[8];
            int methods = CompressedTables.FindWithHeaps(target, targetLayout, targetHeaps);
            if (methods < 0 || row < 1 || row > methods) return false;
            int flags = MethodDefinitions.ReadColumn(target, targetLayout, row, 2);
            if ((flags & 0x2010) != 0x10) return false; // static, not PinvokeImpl
            int type = ObjectLayouts.Owner(target, targetHeaps, targetLayout, row, false);
            // static valuetype W (char*): 00 01 11 <W> 0f 03
            int[] tail = SignatureTail(target, targetHeaps, MethodDefinitions.ReadColumn(target, targetLayout, row, 4), 0x00, 0x11);
            if (tail == null || tail[0] != type << 2 || tail[1] != 2 || target[tail[2]] != 0x0f || target[tail[2] + 1] != 0x03) return false;
            int constructor = Body(target, targetLayout, row, 0x73, 0x06);
            if (constructor < 1 || constructor > methods || ObjectLayouts.Owner(target, targetHeaps, targetLayout, constructor, false) != type ||
                !MatchesAscii(target, targetHeaps, (uint)MethodDefinitions.ReadColumn(target, targetLayout, constructor, 3), ".ctor")) return false;
            // instance void .ctor(char*): 20 01 01 0f 03
            int blob = MethodDefinitions.ReadColumn(target, targetLayout, constructor, 4);
            if (blob < 1 || blob + 6 > targetHeaps[1]) return false;
            uint s = (uint)(targetHeaps[0] + blob);
            if (target[s] != 5 || U32(target, s + 1) != 0x0f010120 || target[s + 5] != 0x03) return false;
            int field = Body(target, targetLayout, constructor, 0x7d, 0x04);
            return field > 0 && OnlyCharacterPointerField(target, targetHeaps, targetLayout, type, field);
        }

        // [coded return type, bytes left, first parameter's offset] of a one-parameter signature with the given
        // calling convention whose return is `element <TypeDefOrRef>`, or null.
        private static int[] SignatureTail(byte[] image, int[] heaps, int blob, int convention, int element)
        {
            if (blob < 1 || blob >= heaps[1]) return null;
            int end = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            if (size < 5 || size > end - at || image[at] != convention || image[at + 1] != 1 || image[at + 2] != element) return null;
            int coded = CompressedUnsigned(image, at + 3, at + size, next);
            if (coded < 0) return null;
            return new[] { coded, at + size - next[0], next[0] };
        }

        // The token row of a seven-byte body `<prefix> <opcode> <token> ret`, where the prefix is ldarg.0 for a
        // newobj and ldarg.0; ldarg.1 for a stfld; 0 when the body differs.
        private static int Body(byte[] image, int[] layout, int row, int opcode, int table)
        {
            var body = new int[6];
            uint rva = unchecked((uint)MethodDefinitions.ReadColumn(image, layout, row, 0));
            if (rva == 0 || MethodBodies.Read(image, rva, body) != 0 || body[5] != 0) return 0;
            uint at = (uint)body[0];
            int prefix = opcode == 0x73 ? 1 : 2;
            if (body[1] != prefix + 6 || image[at] != 0x02 || prefix == 2 && image[at + 1] != 0x03 ||
                image[at + prefix] != opcode || image[at + prefix + 4] != table || image[at + prefix + 5] != 0x2a) return 0;
            return (int)(U32(image, at + (uint)prefix + 1) & 0xffffff);
        }

        private static bool OnlyCharacterPointerField(byte[] image, int[] heaps, int[] layout, int type, int stored)
        {
            var shape = new int[6];
            if (type < 1 || ObjectLayouts.ReadShape(image, heaps, layout, type, shape, true) < 0) return false;
            var field = new int[3];
            bool found = false;
            for (int row = shape[1]; row < shape[1] + shape[2]; row++)
            {
                AssemblyReferences.ReadField(image, layout, shape[0], row, field);
                if ((field[0] & 0x10) != 0) continue; // static
                if (row != stored || field[2] <= 0 || field[2] + 4 > heaps[1]) return false;
                uint at = (uint)(heaps[0] + field[2]);
                // FieldSig 06 0f 03: char*, without custom modifiers
                if (image[at] != 3 || image[at + 1] != 0x06 || image[at + 2] != 0x0f || image[at + 3] != 0x03) return false;
                found = true;
            }
            return found;
        }
    }
}
