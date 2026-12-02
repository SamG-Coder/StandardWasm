using System;
using System.Runtime.InteropServices;

namespace FileQueriesFixture
{
    // Stage 427 (lane E of #329, decision 0154): KERNEL32 GetFileAttributesExW and FindFirstFileExW/FindNextFileW/
    // FindClose in the current directory, with the declarations CoreLib's File, Directory and FileSystemInfo use. On the
    // x86 CLR the oracle runs each case in a fresh temp directory; in Wasm the launch's Win32 mount answers them. Each case
    // creates its files with CreateFileW and deletes them. Each case packs up to six fields of -100..899 into one long.
    static unsafe class Native
    {
        [DllImport("kernel32")]
        public static extern IntPtr CreateFileW(ushort* name, int access, int share, IntPtr attributes, int disposition, int flags, IntPtr template);
        [DllImport("kernel32")] public static extern int WriteFile(IntPtr file, byte* buffer, int count, int* written, IntPtr overlapped);
        [DllImport("kernel32")] public static extern int CloseHandle(IntPtr handle);
        [DllImport("kernel32")] public static extern int DeleteFileW(ushort* name);
        [DllImport("kernel32")] public static extern int GetFileAttributesExW(ushort* name, int level, byte* data);
        [DllImport("kernel32")] public static extern IntPtr FindFirstFileExW(ushort* name, int level, byte* data, int op, IntPtr filter, int flags);
        [DllImport("kernel32")] public static extern int FindNextFileW(IntPtr find, byte* data);
        [DllImport("kernel32")] public static extern int FindClose(IntPtr find);
        [DllImport("kernel32")] public static extern int GetLastError();
        [DllImport("kernel32")] public static extern void SetLastError(int error);
    }

    public static unsafe class Queries
    {
        private static long Pack(long packed, int value) => packed * 1000 + value + 100;
        private static int Flag(bool value) => value ? 1 : 0;

        private static ushort* Text(ushort* buffer, string text)
        {
            for (int i = 0; i < text.Length; i++) buffer[i] = text[i];
            buffer[text.Length] = 0;
            return buffer;
        }

        // Creates name with size bytes of content.
        private static void Make(string name, int size)
        {
            ushort* path = stackalloc ushort[32];
            byte* content = stackalloc byte[16];
            for (int i = 0; i < 16; i++) content[i] = (byte)('a' + i);
            IntPtr file = Native.CreateFileW(Text(path, name), 0x40000000, 0, IntPtr.Zero, 1, 0x80, IntPtr.Zero);
            int written;
            Native.WriteFile(file, content, size, &written, IntPtr.Zero);
            Native.CloseHandle(file);
        }

        private static void Remove(string name)
        {
            ushort* path = stackalloc ushort[32];
            Native.DeleteFileW(Text(path, name));
        }

        // FNV-1a over a name, folded to 0..799.
        private static int Hash(ushort* name)
        {
            uint hash = 2166136261;
            for (int i = 0; name[i] != 0; i++) hash = (hash ^ name[i]) * 16777619;
            return (int)(hash % 800);
        }

        // GetFileAttributesExW: a file (result, attributes, size, creation and last write set), the directory itself, a
        // missing file and a missing directory (errors).
        public static long Attributes()
        {
            Make("a.txt", 5);
            ushort* path = stackalloc ushort[32];
            byte* data = stackalloc byte[36];
            int result = Native.GetFileAttributesExW(Text(path, "a.txt"), 0, data);
            long packed = Pack(0, result);
            packed = Pack(packed, *(int*)data);
            packed = Pack(packed, *(int*)(data + 32) + 10 * *(int*)(data + 28));
            packed = Pack(packed, Flag(*(long*)(data + 4) != 0) + 2 * Flag(*(long*)(data + 20) != 0) +
                4 * Flag(*(long*)(data + 20) >= *(long*)(data + 4)));
            Native.GetFileAttributesExW(Text(path, "."), 0, data);
            packed = Pack(packed, *(int*)data);
            Native.SetLastError(0);
            int missing = Native.GetFileAttributesExW(Text(path, "zz.txt"), 0, data) * 100 + Native.GetLastError();
            int noDirectory = Native.GetFileAttributesExW(Text(path, "nod\\x.txt"), 0, data) * 100 + Native.GetLastError();
            Remove("a.txt");
            return Pack(packed, missing * 10 + noDirectory % 10);
        }

        // Every entry of "*": the count, then hashes of the first four names in order.
        public static long FindAll()
        {
            Make("c.txt", 1); Make("a.txt", 2); Make("B.dat", 3);
            ushort* path = stackalloc ushort[32];
            byte* data = stackalloc byte[600];
            IntPtr find = Native.FindFirstFileExW(Text(path, "*"), 0, data, 0, IntPtr.Zero, 0);
            int count = 0;
            long names = 0;
            if (find != new IntPtr(-1))
            {
                do
                {
                    if (count < 4) names = Pack(names, Hash((ushort*)(data + 44)));
                    count++;
                } while (Native.FindNextFileW(find, data) != 0);
                Native.FindClose(find);
            }
            Remove("a.txt"); Remove("B.dat"); Remove("c.txt");
            return Pack(0, count) * 1000000000000 + names;
        }

        // Pattern counts for "*.txt", "?.dat", "*.*", "A*" and "zz*" (the last a failure, with its error).
        public static long Patterns()
        {
            Make("a.txt", 1); Make("B.dat", 1); Make("ab.txt", 1);
            long packed = 0;
            string[] patterns = { "*.txt", "?.dat", "*.*", "A*" };
            for (int i = 0; i < patterns.Length; i++) packed = Pack(packed, Count(patterns[i]));
            ushort* path = stackalloc ushort[32];
            byte* data = stackalloc byte[600];
            Native.SetLastError(0);
            IntPtr none = Native.FindFirstFileExW(Text(path, "zz*"), 0, data, 0, IntPtr.Zero, 0);
            packed = Pack(packed, (none == new IntPtr(-1) ? 100 : 0) + Native.GetLastError());
            Remove("a.txt"); Remove("B.dat"); Remove("ab.txt");
            return packed;
        }

        private static int Count(string pattern)
        {
            ushort* path = stackalloc ushort[32];
            byte* data = stackalloc byte[600];
            IntPtr find = Native.FindFirstFileExW(Text(path, pattern), 0, data, 0, IntPtr.Zero, 0);
            if (find == new IntPtr(-1)) return -1;
            int count = 0;
            do count++; while (Native.FindNextFileW(find, data) != 0);
            Native.FindClose(find);
            return count;
        }

        // One file's find data (basic info level, no short name): attributes, size, empty alternate name, write time
        // equal to GetFileAttributesExW's; then the end of the listing, and FindClose of INVALID_HANDLE_VALUE (a bogus handle is dereferenced
        // by Windows, so only INVALID_HANDLE_VALUE has a defined answer).
        public static long FindData()
        {
            Make("a.txt", 7);
            ushort* path = stackalloc ushort[32];
            byte* data = stackalloc byte[600];
            byte* attributes = stackalloc byte[36];
            Native.GetFileAttributesExW(Text(path, "a.txt"), 0, attributes);
            IntPtr find = Native.FindFirstFileExW(Text(path, "a.txt"), 1, data, 0, IntPtr.Zero, 0);
            long packed = Pack(0, *(int*)data);
            packed = Pack(packed, *(int*)(data + 32));
            packed = Pack(packed, Flag(*(ushort*)(data + 564) == 0) + 2 * Flag(*(long*)(data + 20) == *(long*)(attributes + 20)));
            Native.SetLastError(0);
            packed = Pack(packed, Native.FindNextFileW(find, data) * 100 + Native.GetLastError());
            packed = Pack(packed, Native.FindClose(find));
            Native.SetLastError(0);
            packed = Pack(packed, Native.FindClose(new IntPtr(-1)) * 100 + Native.GetLastError());
            Remove("a.txt");
            return packed;
        }
    }
}
