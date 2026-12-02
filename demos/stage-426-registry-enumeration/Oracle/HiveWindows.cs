using System.Runtime.InteropServices;

namespace RegistryEnumerationFixture
{
    // The oracle's Hive: a private application hive (RegLoadAppKeyW) in a temporary file, holding the Stage 426 tree.
    // It never touches the user's registry; the hive file is deleted when the oracle exits.
    internal static unsafe class Hive
    {
        // The tree, in creation order. Subkeys: Beta, alpha, Gamma (Windows enumerates them sorted case-insensitively).
        // Values: Zeta = DWORD 7, Alpha = "one", mid = "x2y".
        internal static readonly string[] SubKeys = ["Beta", "alpha", "Gamma"];
        internal static readonly (string Name, int Type, object Value)[] Values = [("Zeta", 4, 7), ("Alpha", 1, "one"), ("mid", 1, "x2y")];

        [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern int RegLoadAppKeyW(string file, out nint key, int access, int options, int reserved);
        [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern int RegCreateKeyExW(nint key, string subKey, int reserved, string? className, int options, int access, nint security, out nint result, out int disposition);
        [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern int RegSetValueExW(nint key, string name, int reserved, int type, byte[] data, int size);
        [DllImport("advapi32")] private static extern int RegCloseKey(nint key);
        [DllImport("advapi32")] private static extern int RegOpenKeyExW(nint key, nint subKey, int options, int access, out nint result);

        private static nint root;
        internal static string? File;

        internal static void Build()
        {
            File = Path.Combine(Path.GetTempPath(), "stage426-" + Environment.ProcessId + ".hive");
            Check(RegLoadAppKeyW(File, out root, 0xF003F, 0, 0), "RegLoadAppKeyW");
            foreach (string name in SubKeys)
            {
                Check(RegCreateKeyExW(root, name, 0, null, 0, 0xF003F, 0, out nint child, out _), "RegCreateKeyExW");
                RegCloseKey(child);
            }
            foreach (var (name, type, value) in Values)
            {
                byte[] data = type == 4 ? BitConverter.GetBytes((int)value) : System.Text.Encoding.Unicode.GetBytes((string)value + "\0");
                Check(RegSetValueExW(root, name, 0, type, data, data.Length), "RegSetValueExW");
            }
        }

        // A fresh handle to the hive root, as the fixture's RegOpenKeyExW returns one.
        internal static IntPtr Open()
        {
            Check(RegOpenKeyExW(root, 0, 0, 0x20019, out nint key), "RegOpenKeyExW");
            return key;
        }

        internal static void Unload()
        {
            RegCloseKey(root);
            foreach (string file in new[] { File!, File + ".LOG1", File + ".LOG2" })
                try { System.IO.File.Delete(file); } catch (IOException) { }
        }

        private static void Check(int result, string call)
        {
            if (result != 0) throw new InvalidOperationException(call + " returned " + result);
        }
    }
}
