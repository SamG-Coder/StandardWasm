using System;
using System.Runtime.InteropServices;

namespace RegistryEnumerationFixture
{
    // The fixture's Hive: the Stage 426 tree in the launch's registry snapshot, which verify.mjs builds from the tree
    // the oracle recorded (decision 0153).
    internal static unsafe class Hive
    {
        [DllImport("advapi32.dll", EntryPoint = "RegOpenKeyExW")]
        private static extern int RegOpenKeyExW(IntPtr parent, char* subKey, int options, int access, IntPtr* result);

        internal static IntPtr Open()
        {
            const string path = "Software\\StandardWasm\\Stage426";
            char* name = stackalloc char[40];
            for (int i = 0; i < path.Length; i++) name[i] = path[i];
            name[path.Length] = '\0';
            IntPtr key;
            int result = RegOpenKeyExW(new IntPtr(unchecked((int)0x80000001)), name, 0, 0x20019, &key);
            if (result != 0) throw new InvalidOperationException("Stage 426 key " + result);
            return key;
        }
    }
}
