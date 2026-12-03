using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnrepresentedGenericArguments
{
    public static class Kernels
    {
        private static int Describe(Type type)
        {
            int total = 0;
            foreach (Type argument in type.GetGenericArguments()) total = total * 10 + argument.Name.Length;
            return total;
        }

        // Ordinary generic descriptors in a module that also holds List<Assembly>'s descriptor.
        public static int CoreLibArguments() => Describe(typeof(Dictionary<string, int>));
        public static int MixedDescriptors()
        {
            Type plain = typeof(KeyValuePair<long, string>), assemblies = typeof(List<Assembly>);
            return Describe(plain) * 10 + (assemblies.IsGenericType ? 1 : 0);
        }

        // System.Reflection.Assembly has no runtime descriptor here, so reading these arguments traps.
        public static int TrapAssemblyArguments() => typeof(List<Assembly>).GetGenericArguments().Length;
    }
}
