using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

// CsWin32's shapes, which the dedicated KERNEL32 activation-context bindings match.
namespace Windows.Win32.Foundation
{
    internal struct BOOL { internal readonly int Value; }
    internal unsafe struct HANDLE
    {
        internal readonly void* Value;
        internal HANDLE(void* value) => Value = value;
    }
}

namespace ActivationFilesFixture
{
    // Stage 394 (issues #274 and #329, lane E, decision 0120): an activation context made from a
    // manifest file, as ThemingScope.CreateActivationContext(Stream) makes it for unchanged
    // Application.EnableVisualStyles. That method writes the visual styles manifest with
    // FileStream(path, CreateNew, ReadWrite, ReadWrite | Delete), calls CreateActCtx with only
    // cbSize and lpSource set, and deletes the file. On the x86 CLR the oracle runs each case in a
    // fresh temp directory with the real kernel32. In Wasm the launch's Win32 mount holds the file.
    // Each case packs up to six fields of -100..899 into one long (see Pack).
    [StructLayout(LayoutKind.Sequential)]
    internal struct ACTCTXW
    {
        internal uint Size, Flags;
        internal nint Source;
        internal ushort ProcessorArchitecture, Language;
        internal nint AssemblyDirectory, Resource, ApplicationName, Module;
    }

    internal static unsafe class Native
    {
        [DllImport("KERNEL32.dll", EntryPoint = "CreateActCtxW", ExactSpelling = true)]
        internal static extern HANDLE CreateActCtx(ACTCTXW* request);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern BOOL GetCurrentActCtx(HANDLE* current);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern BOOL ActivateActCtx(HANDLE handle, nuint* cookie);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern BOOL DeactivateActCtx(uint flags, nuint cookie);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern void ReleaseActCtx(HANDLE handle);

        // CoreLib's file declarations (decision 0119).
        [DllImport("kernel32")]
        internal static extern IntPtr CreateFileW(ushort* name, int access, int share, void* attributes, int disposition, int flags, IntPtr template);
        [DllImport("kernel32")] internal static extern int WriteFile(IntPtr file, byte* buffer, int count, int* written, void* overlapped);
        [DllImport("kernel32")] internal static extern int CloseHandle(IntPtr handle);
        [DllImport("kernel32")] internal static extern int DeleteFileW(ushort* name);
        [DllImport("kernel32")] internal static extern int GetLastError();
        [DllImport("kernel32")] internal static extern void SetLastError(int error);
    }

    public static unsafe class ActivationFiles
    {
        // The Common Controls 6 dependency that WinForms' visual styles manifest declares.
        private const string Manifest =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" +
            "<assembly xmlns=\"urn:schemas-microsoft-com:asm.v1\" manifestVersion=\"1.0\">\r\n" +
            "  <dependency>\r\n" +
            "    <dependentAssembly>\r\n" +
            "      <assemblyIdentity type=\"win32\" name=\"Microsoft.Windows.Common-Controls\" version=\"6.0.0.0\"" +
            " processorArchitecture=\"*\" publicKeyToken=\"6595b64144ccf1df\" language=\"*\" />\r\n" +
            "    </dependentAssembly>\r\n" +
            "  </dependency>\r\n" +
            "</assembly>\r\n";

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // Writes text as ASCII bytes the way ThemingScope's FileStream opens the file.
        private static void WriteText(string name, string text)
        {
            byte* bytes = stackalloc byte[text.Length];
            for (int i = 0; i < text.Length; i++) bytes[i] = (byte)text[i];
            int* written = stackalloc int[1];
            IntPtr file;
            fixed (char* path = name)
                file = Native.CreateFileW((ushort*)path, unchecked((int)0xC0000000), 7, null, 1, 0x80, IntPtr.Zero);
            Native.WriteFile(file, bytes, text.Length, written, null);
            Native.CloseHandle(file);
        }

        private static int Remove(string name) { fixed (char* path = name) return Native.DeleteFileW((ushort*)path); }

        // CreateActCtx with only cbSize and lpSource, as ThemingScope does. *error gets GetLastError.
        private static HANDLE Create(string name, int* error)
        {
            ACTCTXW* request = stackalloc ACTCTXW[1];
            byte* raw = (byte*)request;
            for (int i = 0; i < sizeof(ACTCTXW); i++) raw[i] = 0;
            request->Size = (uint)sizeof(ACTCTXW);
            HANDLE handle;
            fixed (char* path = name)
            {
                request->Source = (nint)path;
                Native.SetLastError(0);
                handle = Native.CreateActCtx(request);
                *error = Native.GetLastError();
            }
            return handle;
        }

        // Activate, read back the current context, deactivate: bit 0 activated, 1 current is the
        // context, 2 deactivated.
        private static int Cycle(HANDLE handle)
        {
            nuint* cookie = stackalloc nuint[1];
            HANDLE* current = stackalloc HANDLE[1];
            *cookie = 0;
            int result = Native.ActivateActCtx(handle, cookie).Value != 0 ? 1 : 0;
            if (Native.GetCurrentActCtx(current).Value != 0)
            {
                if (current->Value == handle.Value) result |= 2;
                if (current->Value != null) Native.ReleaseActCtx(*current);
            }
            if (Native.DeactivateActCtx(0, *cookie).Value != 0) result |= 4;
            return result;
        }

        // The WinForms sequence: write the manifest, create, delete the file, then use the context.
        public static long FromManifestFile()
        {
            int* error = stackalloc int[1];
            WriteText("visual.manifest", Manifest);
            HANDLE handle = Create("visual.manifest", error);
            int created = (nint)handle.Value != -1 ? 1 : 0, createError = *error;
            int deleted = Remove("visual.manifest");
            int cycle = created != 0 ? Cycle(handle) : 0;
            if (created != 0) Native.ReleaseActCtx(handle);
            return Pack(Pack(Pack(Pack(0, created), createError), deleted), cycle);
        }

        // A missing manifest file.
        public static long MissingFile()
        {
            int* error = stackalloc int[1];
            HANDLE handle = Create("missing.manifest", error);
            return Pack(Pack(0, (nint)handle.Value == -1 ? 1 : 0), *error / 10) * 1000 + *error % 10 + 100;
        }

        // A file that is not a manifest at all.
        public static long NotAManifest()
        {
            int* error = stackalloc int[1];
            WriteText("plain.manifest", "this is not xml");
            HANDLE handle = Create("plain.manifest", error);
            Remove("plain.manifest");
            int failed = (nint)handle.Value == -1 ? 1 : 0;
            if (failed == 0) Native.ReleaseActCtx(handle);
            return Pack(Pack(Pack(0, failed), *error / 100), *error % 100);
        }

        // An empty file.
        public static long EmptyFile()
        {
            int* error = stackalloc int[1];
            WriteText("empty.manifest", "");
            HANDLE handle = Create("empty.manifest", error);
            Remove("empty.manifest");
            int failed = (nint)handle.Value == -1 ? 1 : 0;
            if (failed == 0) Native.ReleaseActCtx(handle);
            return Pack(Pack(Pack(0, failed), *error / 100), *error % 100);
        }
    }
}
