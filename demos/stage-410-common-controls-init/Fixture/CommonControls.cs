using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

namespace Windows.Win32.Foundation
{
    internal struct BOOL { internal readonly int Value; }
    internal unsafe struct HANDLE
    {
        internal readonly void* Value;
        internal HANDLE(void* value) => Value = value;
    }
}

namespace CommonControlsFixture
{
    // Stage 410 (issues #274 and #329, lane E, decision 0121): COMCTL32 InitCommonControlsEx inside the
    // Common Controls 6 activation context that EnableVisualStyles activates. On the x86 CLR each case
    // runs in a fresh temp directory with the real DLLs; in Wasm the launch host answers them. Each
    // case packs up to six fields of -100..899 into one long (see Pack).
    [StructLayout(LayoutKind.Sequential)]
    internal struct ACTCTXW
    {
        internal uint Size, Flags;
        internal nint Source;
        internal ushort ProcessorArchitecture, Language;
        internal nint AssemblyDirectory, Resource, ApplicationName, Module;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct INITCOMMONCONTROLSEX { internal uint Size, Classes; }

    internal static unsafe class Native
    {
        [DllImport("KERNEL32.dll", EntryPoint = "CreateActCtxW", ExactSpelling = true)]
        internal static extern HANDLE CreateActCtx(ACTCTXW* request);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern BOOL ActivateActCtx(HANDLE handle, nuint* cookie);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern BOOL DeactivateActCtx(uint flags, nuint cookie);
        [DllImport("KERNEL32.dll", ExactSpelling = true)] internal static extern void ReleaseActCtx(HANDLE handle);
        [DllImport("kernel32")]
        internal static extern IntPtr CreateFileW(ushort* name, int access, int share, void* attributes, int disposition, int flags, IntPtr template);
        [DllImport("kernel32")] internal static extern int WriteFile(IntPtr file, byte* buffer, int count, int* written, void* overlapped);
        [DllImport("kernel32")] internal static extern int CloseHandle(IntPtr handle);
        [DllImport("kernel32")] internal static extern int DeleteFileW(ushort* name);
        [DllImport("kernel32")] internal static extern int GetLastError();
        [DllImport("kernel32")] internal static extern void SetLastError(int error);

        [DllImport("comctl32")] internal static extern int InitCommonControlsEx(INITCOMMONCONTROLSEX* request);

    }

    public static unsafe class CommonControls
    {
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
        // ICC_WIN95_CLASSES ... ICC_STANDARD_CLASSES and ICC_LINK_CLASS: every defined bit.
        private const uint AllClasses = 0x0000FFFF;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // Activates the Common Controls 6 context as ThemingScope does, runs nothing else.
        private static HANDLE Activate(nuint* cookie)
        {
            byte* bytes = stackalloc byte[Manifest.Length];
            for (int i = 0; i < Manifest.Length; i++) bytes[i] = (byte)Manifest[i];
            int* written = stackalloc int[1];
            IntPtr file;
            fixed (char* path = "cc6.manifest")
            {
                file = Native.CreateFileW((ushort*)path, unchecked((int)0xC0000000), 7, null, 1, 0x80, IntPtr.Zero);
                Native.WriteFile(file, bytes, Manifest.Length, written, null);
                Native.CloseHandle(file);
            }
            ACTCTXW* request = stackalloc ACTCTXW[1];
            byte* raw = (byte*)request;
            for (int i = 0; i < sizeof(ACTCTXW); i++) raw[i] = 0;
            request->Size = (uint)sizeof(ACTCTXW);
            HANDLE context;
            fixed (char* path = "cc6.manifest")
            {
                request->Source = (nint)path;
                context = Native.CreateActCtx(request);
                Native.DeleteFileW((ushort*)path);
            }
            Native.ActivateActCtx(context, cookie);
            return context;
        }

        private static int Init(uint size, uint classes)
        {
            INITCOMMONCONTROLSEX* request = stackalloc INITCOMMONCONTROLSEX[1];
            request->Size = size;
            request->Classes = classes;
            Native.SetLastError(5); // seeded: InitCommonControlsEx leaves the last error alone
            return Native.InitCommonControlsEx(request);
        }

        // InitCommonControlsEx with every defined class, one class, a wrong size, and an undefined bit.
        public static long InitCommonControls()
        {
            nuint* cookie = stackalloc nuint[1];
            HANDLE context = Activate(cookie);
            int all = Init(8, AllClasses);
            int one = Init(8, 0x8000);
            int none = Init(8, 0);
            int wrongSize = Init(12, 0xff);
            int wrongSizeError = Native.GetLastError();
            int undefined = Init(8, 0x00010000);
            int undefinedError = Native.GetLastError();
            Native.DeactivateActCtx(0, *cookie);
            Native.ReleaseActCtx(context);
            return Pack(Pack(Pack(Pack(Pack(0, all | one << 1 | none << 2), wrongSize), wrongSizeError), undefined), undefinedError);
        }
    }
}
