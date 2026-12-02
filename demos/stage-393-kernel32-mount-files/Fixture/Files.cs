using System;
using System.Runtime.InteropServices;

namespace MountFilesFixture
{
    // Stage 393 (issues #274 and #329, lane E, decision 0119): KERNEL32 file creation, reads and
    // writes in the current directory, with the declarations CoreLib's FileStream and SafeFileHandle
    // use. Unchanged WinForms reaches them from Application.EnableVisualStyles, which copies the
    // visual styles manifest to a temp file. On the x86 CLR the oracle runs each case in a fresh
    // temp directory. In Wasm the launch's Win32 mount answers them. Each case packs up to six
    // fields of -100..899 into one long (see Pack).
    [StructLayout(LayoutKind.Sequential)]
    public struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    // NativeOverlapped on x86: Internal, InternalHigh, Offset, OffsetHigh, EventHandle.
    [StructLayout(LayoutKind.Sequential)]
    public struct Overlapped
    {
        public IntPtr Internal, InternalHigh;
        public int Offset, OffsetHigh;
        public IntPtr EventHandle;
    }

    // FILE_STANDARD_INFO.
    [StructLayout(LayoutKind.Sequential)]
    public struct StandardInfo
    {
        public long AllocationSize, EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending, Directory;
        public ushort Padding;
    }

    static unsafe class Native
    {
        [DllImport("kernel32")]
        public static extern IntPtr CreateFileW(ushort* name, int access, int share, SecurityAttributes* attributes,
            int disposition, int flags, IntPtr template);
        [DllImport("kernel32")] public static extern int WriteFile(IntPtr file, byte* buffer, int count, int* written, Overlapped* overlapped);
        [DllImport("kernel32")] public static extern int ReadFile(IntPtr file, byte* buffer, int count, int* read, Overlapped* overlapped);
        [DllImport("kernel32")] public static extern int GetFileType(IntPtr file);
        [DllImport("kernel32")] public static extern int FlushFileBuffers(IntPtr file);
        [DllImport("kernel32")] public static extern int GetFileInformationByHandleEx(IntPtr file, int infoClass, void* info, uint size);
        [DllImport("kernel32")] public static extern int SetFileInformationByHandle(IntPtr file, int infoClass, void* info, uint size);
        [DllImport("kernel32")] public static extern int CloseHandle(IntPtr handle);
        [DllImport("kernel32")] public static extern int DeleteFileW(ushort* name);
        [DllImport("kernel32")] public static extern int GetLastError();
        [DllImport("kernel32")] public static extern void SetLastError(int error);
    }

    public static unsafe class Files
    {
        private const int GenericRead = unchecked((int)0x80000000), GenericWrite = 0x40000000, Delete = 0x10000;
        private const int ShareRead = 1, ShareWrite = 2, ShareDelete = 4;
        private const int CreateNew = 1, CreateAlways = 2, OpenExisting = 3, OpenAlways = 4, TruncateExisting = 5;
        private const int Normal = 0x80;
        private const int FileStandardInfo = 1, FileEndOfFileInfo = 6;

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        // CreateFileW as SafeFileHandle.Open calls it: a SECURITY_ATTRIBUTES without inheritance.
        // Returns the handle; *error receives GetLastError right after the call.
        private static IntPtr Open(string name, int access, int share, int disposition, int* error)
        {
            SecurityAttributes* attributes = stackalloc SecurityAttributes[1];
            attributes->Length = 12; attributes->SecurityDescriptor = IntPtr.Zero; attributes->InheritHandle = 0;
            Native.SetLastError(0);
            IntPtr handle;
            fixed (char* text = name) handle = Native.CreateFileW((ushort*)text, access, share, attributes, disposition, Normal, IntPtr.Zero);
            *error = Native.GetLastError();
            return handle;
        }

        private static int Remove(string name) { fixed (char* text = name) return Native.DeleteFileW((ushort*)text); }

        // WriteFile or ReadFile at an offset through an OVERLAPPED, as RandomAccess does on a
        // synchronous handle. Returns the BOOL; *count receives the bytes transferred.
        private static int Write(IntPtr file, byte* data, int length, int offset, int* count)
        {
            Overlapped* overlapped = stackalloc Overlapped[1];
            overlapped->Internal = IntPtr.Zero; overlapped->InternalHigh = IntPtr.Zero;
            overlapped->Offset = offset; overlapped->OffsetHigh = 0; overlapped->EventHandle = IntPtr.Zero;
            *count = -1;
            return Native.WriteFile(file, data, length, count, overlapped);
        }

        private static int Read(IntPtr file, byte* data, int length, int offset, int* count)
        {
            Overlapped* overlapped = stackalloc Overlapped[1];
            overlapped->Internal = IntPtr.Zero; overlapped->InternalHigh = IntPtr.Zero;
            overlapped->Offset = offset; overlapped->OffsetHigh = 0; overlapped->EventHandle = IntPtr.Zero;
            *count = -1;
            return Native.ReadFile(file, data, length, count, overlapped);
        }

        private static long Size(IntPtr file)
        {
            StandardInfo* info = stackalloc StandardInfo[1];
            info->EndOfFile = -1;
            return Native.GetFileInformationByHandleEx(file, FileStandardInfo, info, 24) != 0 ? info->EndOfFile : -2;
        }

        // Create a new file, check its type, write "hello" at 0 and "abc" at 10 (a zero-filled gap).
        public static long CreateAndWrite()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            byte* data = stackalloc byte[8];
            IntPtr file = Open("write.txt", GenericRead | GenericWrite, ShareRead, CreateNew, error);
            int created = file != (IntPtr)(-1) ? 1 : 0, createError = *error;
            int type = Native.GetFileType(file);
            data[0] = (byte)'h'; data[1] = (byte)'e'; data[2] = (byte)'l'; data[3] = (byte)'l'; data[4] = (byte)'o';
            int first = Write(file, data, 5, 0, count);
            int firstCount = *count;
            data[0] = (byte)'a'; data[1] = (byte)'b'; data[2] = (byte)'c';
            int second = Write(file, data, 3, 10, count);
            int size = (int)Size(file);
            Native.CloseHandle(file);
            Remove("write.txt");
            return Pack(Pack(Pack(Pack(Pack(Pack(0, created | first << 1 | second << 2), createError), type), firstCount), *count), size);
        }

        // Read back across the gap, then at and past the end of the file.
        public static long ReadBack()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            byte* data = stackalloc byte[16];
            IntPtr file = Open("read.txt", GenericRead | GenericWrite, ShareRead, CreateNew, error);
            for (int i = 0; i < 6; i++) data[i] = (byte)('0' + i);
            Write(file, data, 6, 0, count);
            Write(file, data, 2, 9, count);
            for (int i = 0; i < 16; i++) data[i] = 0xee;
            int read = Read(file, data, 8, 4, count);
            int got = *count;
            // '4','5',0,0,0,'0','1',then 0xee: a checksum of the bytes read.
            int sum = 0;
            for (int i = 0; i < 8; i++) sum = (sum * 7 + data[i]) % 800;
            int atEnd = Read(file, data, 4, 11, count);
            int atEndError = Native.GetLastError(), atEndCount = *count;
            int past = Read(file, data, 4, 50, count);
            int pastError = Native.GetLastError();
            Native.CloseHandle(file);
            Remove("read.txt");
            return Pack(Pack(Pack(Pack(Pack(Pack(0, read | atEnd << 1 | past << 2), got), sum), atEndError), atEndCount), pastError);
        }

        // CREATE_NEW, CREATE_ALWAYS, OPEN_EXISTING, OPEN_ALWAYS and TRUNCATE_EXISTING on missing and
        // existing files: the handle and GetLastError of each.
        public static long Dispositions()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            byte* data = stackalloc byte[4];
            IntPtr missing = Open("disp.txt", GenericRead, ShareRead, OpenExisting, error);
            int missingError = *error;
            IntPtr created = Open("disp.txt", GenericRead | GenericWrite, ShareRead, OpenAlways, error);
            int createdError = *error;
            data[0] = 1; data[1] = 2; data[2] = 3;
            Write(created, data, 3, 0, count);
            Native.CloseHandle(created);
            IntPtr again = Open("disp.txt", GenericRead, ShareRead, CreateNew, error);
            int againError = *error;
            IntPtr existing = Open("disp.txt", GenericRead, ShareRead, OpenAlways, error);
            int existingError = *error;
            Native.CloseHandle(existing);
            IntPtr replaced = Open("disp.txt", GenericRead | GenericWrite, ShareRead, CreateAlways, error);
            int replacedError = *error;
            int replacedSize = (int)Size(replaced);
            Native.CloseHandle(replaced);
            Remove("disp.txt");
            int handles = (missing == (IntPtr)(-1) ? 1 : 0) | (created != (IntPtr)(-1) ? 2 : 0) | (again == (IntPtr)(-1) ? 4 : 0) |
                (existing != (IntPtr)(-1) ? 8 : 0) | (replaced != (IntPtr)(-1) ? 16 : 0);
            return Pack(Pack(Pack(Pack(Pack(Pack(0, handles), missingError), createdError), againError), existingError / 10),
                replacedError / 10 * 10 + replacedSize);
        }

        // TRUNCATE_EXISTING empties a file and needs write access.
        public static long Truncation()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            byte* data = stackalloc byte[4];
            IntPtr file = Open("trunc.txt", GenericWrite, ShareRead, CreateNew, error);
            Write(file, data, 4, 0, count);
            Native.CloseHandle(file);
            IntPtr readOnly = Open("trunc.txt", GenericRead, ShareRead, TruncateExisting, error);
            int readOnlyError = *error;
            IntPtr writable = Open("trunc.txt", GenericRead | GenericWrite, ShareRead, TruncateExisting, error);
            int writableError = *error;
            int size = (int)Size(writable);
            Native.CloseHandle(writable);
            IntPtr missing = Open("nothing.txt", GenericWrite, ShareRead, TruncateExisting, error);
            int missingError = *error;
            Remove("trunc.txt");
            return Pack(Pack(Pack(Pack(Pack(0, (readOnly == (IntPtr)(-1) ? 1 : 0) | (writable != (IntPtr)(-1) ? 2 : 0) |
                (missing == (IntPtr)(-1) ? 4 : 0)), readOnlyError), writableError), size), missingError);
        }

        // A second open must allow the first one's access, and the first one's share mode must allow
        // the second one's access.
        public static long Sharing()
        {
            int* error = stackalloc int[1];
            IntPtr writer = Open("share.txt", GenericRead | GenericWrite, ShareRead, CreateNew, error);
            IntPtr reader = Open("share.txt", GenericRead, ShareRead | ShareWrite, OpenExisting, error);
            int readerError = *error;
            IntPtr strictReader = Open("share.txt", GenericRead, ShareRead, OpenExisting, error);
            int strictError = *error;
            IntPtr secondWriter = Open("share.txt", GenericWrite, ShareRead | ShareWrite, OpenExisting, error);
            int secondWriterError = *error;
            Native.CloseHandle(reader);
            Native.CloseHandle(writer);
            IntPtr afterClose = Open("share.txt", GenericWrite, ShareRead, OpenExisting, error);
            int afterError = *error;
            Native.CloseHandle(afterClose);
            Remove("share.txt");
            int handles = (reader != (IntPtr)(-1) ? 1 : 0) | (strictReader == (IntPtr)(-1) ? 2 : 0) |
                (secondWriter == (IntPtr)(-1) ? 4 : 0) | (afterClose != (IntPtr)(-1) ? 8 : 0);
            return Pack(Pack(Pack(Pack(Pack(0, handles), readerError), strictError), secondWriterError), afterError);
        }

        // DeleteFileW on an open file: refused without FILE_SHARE_DELETE; with it, the name goes
        // away and the open handle keeps working.
        public static long DeleteWhileOpen()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            byte* data = stackalloc byte[4];
            IntPtr strict = Open("del1.txt", GenericRead | GenericWrite, ShareRead, CreateNew, error);
            int refused = Remove("del1.txt");
            int refusedError = Native.GetLastError();
            Native.CloseHandle(strict);
            int afterClose = Remove("del1.txt");
            IntPtr shared = Open("del2.txt", GenericRead | GenericWrite, ShareRead | ShareDelete, CreateNew, error);
            int deleted = Remove("del2.txt");
            IntPtr reopen = Open("del2.txt", GenericRead, ShareRead | ShareWrite | ShareDelete, OpenExisting, error);
            int reopenError = *error;
            data[0] = 7;
            int stillWrites = Write(shared, data, 1, 0, count);
            Native.CloseHandle(shared);
            IntPtr gone = Open("del2.txt", GenericRead, ShareRead, OpenExisting, error);
            int goneError = *error;
            return Pack(Pack(Pack(Pack(Pack(Pack(0, refused | afterClose << 1 | deleted << 2 | stillWrites << 3), refusedError),
                reopen == (IntPtr)(-1) ? 1 : 0), reopenError), gone == (IntPtr)(-1) ? 1 : 0), goneError);
        }

        // FileEndOfFileInfo extends with zeros and truncates; FlushFileBuffers needs write access.
        public static long EndOfFileAndFlush()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            long* end = stackalloc long[1];
            byte* data = stackalloc byte[8];
            IntPtr file = Open("eof.txt", GenericRead | GenericWrite, ShareRead, CreateNew, error);
            Write(file, data, 4, 0, count);
            *end = 20;
            int extended = Native.SetFileInformationByHandle(file, FileEndOfFileInfo, end, 8);
            int extendedSize = (int)Size(file);
            *end = 2;
            int truncated = Native.SetFileInformationByHandle(file, FileEndOfFileInfo, end, 8);
            int truncatedSize = (int)Size(file);
            int flushed = Native.FlushFileBuffers(file);
            Native.CloseHandle(file);
            IntPtr reader = Open("eof.txt", GenericRead, ShareRead, OpenExisting, error);
            int readerFlush = Native.FlushFileBuffers(reader);
            int readerFlushError = Native.GetLastError();
            Native.CloseHandle(reader);
            Remove("eof.txt");
            return Pack(Pack(Pack(Pack(Pack(0, extended | truncated << 1 | flushed << 2 | readerFlush << 3), extendedSize),
                truncatedSize), readerFlushError), 0);
        }

        // Writing through a read-only handle and reading through a write-only one are access denied.
        public static long AccessErrors()
        {
            int* error = stackalloc int[1];
            int* count = stackalloc int[1];
            byte* data = stackalloc byte[4];
            IntPtr writer = Open("access.txt", GenericWrite, ShareRead | ShareWrite, CreateNew, error);
            int readThroughWriter = Read(writer, data, 1, 0, count);
            int readError = Native.GetLastError();
            IntPtr reader = Open("access.txt", GenericRead, ShareRead | ShareWrite, OpenExisting, error);
            int writeThroughReader = Write(reader, data, 1, 0, count);
            int writeError = Native.GetLastError();
            Native.CloseHandle(reader);
            Native.CloseHandle(writer);
            int closed = Native.WriteFile(writer, data, 1, count, null);
            int closedError = Native.GetLastError();
            Remove("access.txt");
            return Pack(Pack(Pack(Pack(0, readThroughWriter | writeThroughReader << 1 | closed << 2), readError), writeError), closedError);
        }

        // Directories and missing parents: opening a missing directory path, a name with a wildcard.
        public static long PathErrors()
        {
            int* error = stackalloc int[1];
            IntPtr missingParent = Open(@"nosuchdir\file.txt", GenericWrite, ShareRead, CreateNew, error);
            int missingParentError = *error;
            IntPtr wildcard = Open("bad*.txt", GenericWrite, ShareRead, CreateNew, error);
            int wildcardError = *error;
            IntPtr directory = Open(".", GenericRead, ShareRead | ShareWrite, OpenExisting, error);
            int directoryError = *error;
            return Pack(Pack(Pack(Pack(0, (missingParent == (IntPtr)(-1) ? 1 : 0) | (wildcard == (IntPtr)(-1) ? 2 : 0) |
                (directory == (IntPtr)(-1) ? 4 : 0)), missingParentError), wildcardError), directoryError);
        }
    }
}
