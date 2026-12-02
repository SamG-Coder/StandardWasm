using System;
using System.Runtime.InteropServices;

namespace RegistryEnumerationFixture
{
    // Stage 426 (lane E of #329, decision 0153): advapi32 RegEnumKeyExW, RegEnumValueW and RegQueryInfoKeyW over one
    // fixed key tree. The same case code is compiled twice. In the oracle (Windows x86 CLR), Hive.Open loads a private
    // application hive (RegLoadAppKeyW) built with the tree, so the user's registry is never touched. In the fixture
    // (Wasm), Hive.Open opens the same tree in the launch's registry snapshot. Each case packs up to six fields of
    // -100..899 into one long (see Pack); names compare through FNV-1a hashes folded to 0..799.
    public static unsafe class Cases
    {
        [DllImport("advapi32.dll", EntryPoint = "RegEnumKeyExW")]
        private static extern int RegEnumKeyExW(IntPtr key, int index, char* name, int* nameLength, IntPtr reserved,
            char* className, int* classLength, long* lastWrite);
        [DllImport("advapi32.dll", EntryPoint = "RegEnumValueW")]
        private static extern int RegEnumValueW(IntPtr key, int index, char* name, int* nameLength, IntPtr reserved,
            int* type, byte* data, int* dataLength);
        [DllImport("advapi32.dll", EntryPoint = "RegQueryInfoKeyW")]
        private static extern int RegQueryInfoKeyW(IntPtr key, char* className, int* classLength, IntPtr reserved, int* subKeys,
            int* maxSubKeyLength, int* maxClassLength, int* values, int* maxValueNameLength, int* maxValueLength,
            int* securityDescriptor, long* lastWrite);
        [DllImport("advapi32.dll", EntryPoint = "RegCloseKey")]
        private static extern int RegCloseKey(IntPtr key);

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        private static int Hash(char* text, int units)
        {
            uint hash = 2166136261;
            for (int i = 0; i < units; i++) hash = (hash ^ text[i]) * 16777619;
            return (int)(hash % 800);
        }

        // Subkeys by index: the result, the name length and its hash, for indexes 0..2; index 3 ends the list.
        public static long EnumerateKeys()
        {
            IntPtr key = Hive.Open();
            char* name = stackalloc char[64];
            long packed = 0;
            for (int index = 0; index < 3; index++)
            {
                int length = 64;
                int result = RegEnumKeyExW(key, index, name, &length, IntPtr.Zero, null, null, null);
                packed = Pack(packed, result == 0 ? Hash(name, length) : -1 - result % 99);
            }
            int end = 64;
            packed = Pack(packed, RegEnumKeyExW(key, 3, name, &end, IntPtr.Zero, null, null, null) % 900);
            RegCloseKey(key);
            return packed;
        }

        // A name buffer too small for subkey 0, and the last-write time output: the result, the length written back,
        // and 1 when the FILETIME is nonzero.
        public static long KeyEdges()
        {
            IntPtr key = Hive.Open();
            char* name = stackalloc char[64];
            int length = 3;
            long packed = Pack(0, RegEnumKeyExW(key, 0, name, &length, IntPtr.Zero, null, null, null) % 900);
            packed = Pack(packed, length);
            long written = 0;
            int full = 64;
            packed = Pack(packed, RegEnumKeyExW(key, 1, name, &full, IntPtr.Zero, null, null, &written));
            packed = Pack(packed, written != 0 ? 1 : 0);
            RegCloseKey(key);
            return packed;
        }

        // Values by index: name hash and type, then the data size, for indexes 0..2.
        public static long EnumerateValues()
        {
            IntPtr key = Hive.Open();
            char* name = stackalloc char[64];
            byte* data = stackalloc byte[64];
            long packed = 0;
            for (int index = 0; index < 3; index++)
            {
                int length = 64, type = -1, size = 64;
                int result = RegEnumValueW(key, index, name, &length, IntPtr.Zero, &type, data, &size);
                packed = Pack(packed, result == 0 ? Hash(name, length) : -1 - result % 99);
                packed = packed * 100 + type * 10 + size % 10;
            }
            RegCloseKey(key);
            return packed;
        }

        // Value edges: past the end, a small name buffer, a small data buffer (the size needed is written back), and
        // a null data pointer (the size alone).
        public static long ValueEdges()
        {
            IntPtr key = Hive.Open();
            char* name = stackalloc char[64];
            byte* data = stackalloc byte[64];
            int length = 64, size = 64, type = 0;
            long packed = Pack(0, RegEnumValueW(key, 3, name, &length, IntPtr.Zero, &type, data, &size) % 900);
            length = 2; size = 64;
            packed = Pack(packed, RegEnumValueW(key, 1, name, &length, IntPtr.Zero, &type, data, &size) % 900);
            length = 64; size = 2;
            packed = Pack(packed, RegEnumValueW(key, 1, name, &length, IntPtr.Zero, &type, data, &size) % 900);
            packed = Pack(packed, size);
            length = 64; size = 0;
            packed = Pack(packed, RegEnumValueW(key, 1, name, &length, IntPtr.Zero, &type, null, &size));
            packed = Pack(packed, size);
            RegCloseKey(key);
            return packed;
        }

        // RegQueryInfoKeyW: subkey and value counts and the longest name and data sizes.
        public static long KeyInfo()
        {
            IntPtr key = Hive.Open();
            int subKeys, maxSubKey, maxClass, values, maxValueName, maxValue;
            int result = RegQueryInfoKeyW(key, null, null, IntPtr.Zero, &subKeys, &maxSubKey, &maxClass, &values,
                &maxValueName, &maxValue, null, null);
            RegCloseKey(key);
            return Pack(Pack(Pack(Pack(Pack(Pack(0, result), subKeys), maxSubKey), values), maxValueName), maxValue);
        }
    }
}
