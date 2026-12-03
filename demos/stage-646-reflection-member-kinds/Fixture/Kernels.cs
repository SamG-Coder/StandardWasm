using System;
using System.Collections.Generic;
using System.Reflection;

namespace MemberKinds
{
    public sealed class Outer
    {
        public sealed class Inner { }
        private struct Hidden { }
        internal static Type HiddenType => typeof(Hidden);
        internal static Type HiddenArrayType => typeof(Hidden[]);
    }

    internal enum Shade { Light, Dark }

    // Compiled strictly. Each kernel must return the x86 CLR's value in Edge.
    // MemberTypes.TypeInfo is 32 and MemberTypes.NestedType is 128.
    public static class Kernels
    {
        // The callvirt MemberInfo::get_MemberType on a value that is statically a Type descriptor.
        public static int TopLevelType()
        {
            MemberInfo member = typeof(Outer);
            return (int)member.MemberType;
        }

        public static int NestedType()
        {
            MemberInfo member = typeof(Outer.Inner);
            return (int)member.MemberType;
        }

        // Descriptors widened to MemberInfo (decision 0110) through an array element, which is
        // Type.FilterNameImpl's shape in the WinForms trapping build: there the receiver is a MemberInfo parameter.
        public static int WidenedKinds()
        {
            MemberInfo[] members =
            {
                typeof(object), typeof(Outer), typeof(Outer.Inner), Outer.HiddenType, typeof(Shade), typeof(int),
                typeof(List<int>), typeof(List<int>.Enumerator), typeof(Dictionary<int, string>.KeyCollection)
            };
            int total = 0;
            for (int i = 0; i < members.Length; i++) total = total * 2 + (members[i].MemberType == MemberTypes.NestedType ? 1 : 0);
            return total;
        }

        // Arrays have no TypeDef. The CLR answers TypeInfo even for an array of a nested private struct.
        public static int ArrayKinds()
        {
            MemberInfo[] members = { typeof(int[]), typeof(Outer.Inner[]), Outer.HiddenArrayType, typeof(string[]) };
            int total = 0;
            // Two bits per array: 1 for TypeInfo, 2 for NestedType, 3 for anything else.
            for (int i = 0; i < members.Length; i++)
                total = total * 4 + (members[i].MemberType == MemberTypes.TypeInfo ? 1 :
                    members[i].MemberType == MemberTypes.NestedType ? 2 : 3);
            return total;
        }

        // Type.FilterNameImpl's shape (the WinForms trap): MemberType read from a MemberInfo parameter to strip a
        // nested type's enclosing names before matching. (Calling Type.FilterName itself goes through a
        // MemberFilter delegate taking a descriptor argument, which is separate delegate work.)
        private static bool NameMatches(MemberInfo member, string pattern)
        {
            string name = member.Name;
            int start = 0;
            if (member.MemberType == MemberTypes.NestedType)
            {
                // A nested Type's Name has no '+', but FilterNameImpl strips through the last one anyway.
                // (String.Substring is avoided: it reaches an unrelated SearchValues stop.)
                for (int i = 0; i < name.Length; i++) if (name[i] == '+') start = i + 1;
            }
            // A trailing '*' matches any suffix.
            bool wildcard = pattern.Length > 0 && pattern[pattern.Length - 1] == '*';
            int length = wildcard ? pattern.Length - 1 : pattern.Length;
            if (wildcard ? name.Length - start < length : name.Length - start != length) return false;
            for (int i = 0; i < length; i++) if (name[start + i] != pattern[i]) return false;
            return true;
        }

        public static int MemberParameter() =>
            (NameMatches(typeof(Outer.Inner), "Inner") ? 1 : 0) + (NameMatches(typeof(Outer), "Out*") ? 2 : 0) +
            (NameMatches(Outer.HiddenType, "Hid*") ? 4 : 0) + (NameMatches(typeof(List<int>.Enumerator), "Enumerator") ? 8 : 0);

        // callvirt checks for null before the descriptor table.
        public static int NullMember()
        {
            MemberInfo member = Outer.HiddenType.IsValueType ? null : typeof(Outer);
            try
            {
                return (int)member.MemberType;
            }
            catch (NullReferenceException)
            {
                return -7;
            }
        }
    }
}
