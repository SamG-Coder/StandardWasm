using System.Runtime.InteropServices;

// Stage 419 (lane E of #329, decision 0152): the process environment, the system directory and FreeLibrary,
// ranked by the WinForms census beyond the first idle. Each export forwards one probe; the oracle and the Edge
// replay drive them in a fixed script. Names and inputs are chosen by number, so the replay passes only ints.
public static unsafe class ProcessEnvironment
{
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetEnvironmentVariableW(char* name, char* buffer, int size);
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int ExpandEnvironmentStringsW(char* source, char* buffer, int size);
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetSystemDirectoryW(char* buffer, int size);
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int FreeLibrary(nint module);

    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);

    private static string Name(int which) =>
        which == 0 ? "SystemRoot" : which == 1 ? "SYSTEMROOT" : which == 2 ? "windir" : which == 3 ? "SystemDrive" : "StandardWasmMissing";

    private static string Source(int which) =>
        which == 0 ? "%SystemRoot%\\Fonts" : which == 1 ? "%StandardWasmMissing%;%windir%" : which == 2 ? "100%% sure %" :
        which == 3 ? "%SystemDrive%%SystemDrive%" : "plain";

    private static char* Copy(char* target, string text)
    {
        for (int i = 0; i < text.Length; i++) target[i] = text[i];
        target[text.Length] = '\0';
        return target;
    }

    // Text hashed with case folding (FNV-1a over upper-cased UTF-16, folded to 0..999), so a recorded Windows
    // path compares without its install's casing.
    private static int Hash(char* text, int length)
    {
        uint hash = 2166136261;
        for (int i = 0; i < length; i++)
        {
            char c = text[i];
            if (c >= 'a' && c <= 'z') c = (char)(c - 32);
            hash = (hash ^ c) * 16777619;
        }
        return (int)(hash % 1000);
    }

    // GetEnvironmentVariableW into a buffer of size units: the result * 1000 + the hash of the text, or the
    // result alone when it is not a written length.
    public static int Variable(int name, int size)
    {
        char* key = stackalloc char[32];
        char* buffer = stackalloc char[64];
        for (int i = 0; i < 64; i++) buffer[i] = '#';
        int result = GetEnvironmentVariableW(Copy(key, Name(name)), size == 0 ? null : buffer, size);
        return result > 0 && result < size ? result * 1000 + Hash(buffer, result) : result;
    }

    // ExpandEnvironmentStringsW into a buffer of size units: the result * 1000 + the hash of the text
    // (without its terminator), or the result alone when it did not fit.
    public static int Expand(int source, int size)
    {
        char* text = stackalloc char[64];
        char* buffer = stackalloc char[128];
        for (int i = 0; i < 128; i++) buffer[i] = '#';
        int result = ExpandEnvironmentStringsW(Copy(text, Source(source)), size == 0 ? null : buffer, size);
        return result > 0 && result <= size ? result * 1000 + Hash(buffer, result - 1) : result;
    }

    // GetSystemDirectoryW into a buffer of size units, encoded as Variable is.
    public static int SystemDirectory(int size)
    {
        char* buffer = stackalloc char[64];
        int result = GetSystemDirectoryW(size == 0 ? null : buffer, size);
        return result > 0 && result < size ? result * 1000 + Hash(buffer, result) : result;
    }

    public static int Free(int module) => FreeLibrary(module);
}
