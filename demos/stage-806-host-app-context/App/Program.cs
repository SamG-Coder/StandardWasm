using System;
using System.IO;

// An ordinary executable reading AppContext.BaseDirectory, which reads the host property APP_CONTEXT_BASE_DIRECTORY
// that hostfxr sets before Main (decision 0232). The exit code encodes what it saw, so the native CLR, Node and Edge
// runs compare without a console. Codes below 0x100 name the first failed check.
internal static class Program
{
    public static int Main()
    {
        string directory = AppContext.BaseDirectory;
        if (directory.Length == 0 || directory.Length >= 0x100) return 1;
        if (directory[directory.Length - 1] != Path.DirectorySeparatorChar) return 2;
        if (directory[1] != ':' || directory[2] != '\\') return 3;

        // GetData answers the same string; a key the host never set is null.
        if (AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY") is not string data || data != directory) return 4;
        if (AppContext.GetData("STANDARDWASM_NEVER_SET") is not null) return 5;

        // The host's property sits in the ordinary data store: SetData replaces it, as on the CLR.
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", @"D:\Elsewhere\");
        if (AppContext.BaseDirectory != @"D:\Elsewhere\") return 6;
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", directory);
        if (AppContext.BaseDirectory != directory) return 7;

        // Paths relative to the base directory resolve under it.
        if (Path.Combine(directory, "data.json") != directory + "data.json") return 8;
        return 0x5000 + directory.Length;
    }
}
