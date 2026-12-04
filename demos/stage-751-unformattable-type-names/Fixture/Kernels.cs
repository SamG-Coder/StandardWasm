using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnformattableTypeNames
{
    public static class Kernels
    {
        // Names that format, in a module that also holds List<Assembly>'s descriptor.
        public static int IntListFullName() => typeof(List<int>).FullName.Length;
        public static int AssemblyListSimpleName()
        {
            Type type = typeof(List<Assembly>);
            return type.Name.Length * 10 + typeof(Dictionary<string, long>).Name.Length;
        }

        // System.Reflection.Assembly has no runtime identity here, so these names cannot be formatted.
        public static int RejectAssemblyListFullName() => typeof(List<Assembly>).FullName.Length;
        public static int RejectAssemblyListText() => typeof(List<Assembly>).ToString().Length;
    }
}
