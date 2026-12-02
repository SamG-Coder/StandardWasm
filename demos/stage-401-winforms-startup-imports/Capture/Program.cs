using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// Stage 401 (#329, lane F). Runs one unchanged apphost with the import-trace startup hook, on a
// private desktop that nobody ever sees, and reports the outcome as one JSON line.
//
//   Capture <apphost.exe> <hook.dll> <trace.json> <timeout seconds> [script]
//
// script: optional STANDARDWASM_TRACE_SCRIPT value for the hook ("interaction" drives the form past
// the first idle with posted messages; see StartupHook/Interaction.cs).
//
// Owner direction (#329, 2026-12-02) and the coordinator's conditions for this stage:
//   * The app runs on its own CreateDesktop desktop in the current window station. This program never
//     calls SwitchDesktop and never starts anything on the default (input) desktop, so the app's
//     windows never appear on the user's screen, taskbar or Alt+Tab, and no user input reaches them.
//   * The app runs suspended inside a job object with KILL_ON_JOB_CLOSE, so the whole process tree
//     dies when the job handle closes, including if this program itself fails.
//   * A hard timeout terminates the job. The desktop is closed in finally, after the tree has exited.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length is not (4 or 5)) { Console.Error.WriteLine("Capture <apphost.exe> <hook.dll> <trace.json> <timeout seconds> [script]"); return 2; }
        string app = args[0], hook = args[1], trace = args[2];
        int timeout = int.Parse(args[3]) * 1000;
        string desktopName = "StandardWasmTrace-" + Guid.NewGuid().ToString("N");
        nint desktop = 0, job = 0;
        var watch = Stopwatch.StartNew();
        bool timedOut = false;
        uint exitCode = 0;
        try
        {
            desktop = CreateDesktopW(desktopName, 0, 0, 0, GenericAll, 0);
            if (desktop == 0) throw new Win32Exception();
            job = CreateJobObjectW(0, null);
            if (job == 0) throw new Win32Exception();
            var limits = new JobExtendedLimits { BasicLimitFlags = KillOnJobClose };
            if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<JobExtendedLimits>())) throw new Win32Exception();

            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = WindowStation() + "\\" + desktopName };
            string environment = Environment(hook, trace, args.Length == 5 ? args[4] : null);
            if (!CreateProcessW(app, null, 0, 0, false, CreateSuspended | CreateUnicodeEnvironment, environment,
                    System.IO.Path.GetDirectoryName(app), ref startup, out ProcessInformation process))
                throw new Win32Exception();
            try
            {
                if (!AssignProcessToJobObject(job, process.Process)) { TerminateProcess(process.Process, 1); throw new Win32Exception(); }
                ResumeThread(process.Thread);
                if (WaitForSingleObject(process.Process, (uint)timeout) != 0)
                {
                    timedOut = true;
                    TerminateJobObject(job, 0xdead);
                    WaitForSingleObject(process.Process, 10000);
                }
                GetExitCodeProcess(process.Process, out exitCode);
            }
            finally
            {
                CloseHandle(process.Thread);
                CloseHandle(process.Process);
            }
        }
        finally
        {
            // Closing the job kills anything still alive in the tree; only then can the desktop close.
            if (job != 0) { TerminateJobObject(job, 0xdead); CloseHandle(job); }
            if (desktop != 0) CloseDesktop(desktop);
        }
        Console.WriteLine("{\"exitCode\":" + exitCode + ",\"timedOut\":" + (timedOut ? "true" : "false") +
            ",\"milliseconds\":" + watch.ElapsedMilliseconds + "}");
        return timedOut ? 4 : 0;
    }

    // The current environment plus the hook's two variables, as a CREATE_UNICODE_ENVIRONMENT block.
    private static string Environment(string hook, string trace, string? script)
    {
        var variables = new System.Collections.Generic.SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in System.Environment.GetEnvironmentVariables()) variables[(string)entry.Key] = (string)entry.Value!;
        variables["DOTNET_STARTUP_HOOKS"] = hook;
        variables["STANDARDWASM_TRACE_OUT"] = trace;
        if (script != null) variables["STANDARDWASM_TRACE_SCRIPT"] = script;
        else variables.Remove("STANDARDWASM_TRACE_SCRIPT");
        var block = new StringBuilder();
        foreach (var (key, value) in variables) block.Append(key).Append('=').Append(value).Append('\0');
        return block.Append('\0').ToString();
    }

    private static unsafe string WindowStation()
    {
        char* name = stackalloc char[256];
        if (!GetUserObjectInformationW(GetProcessWindowStation(), 2, name, 512, out _)) throw new Win32Exception();
        return new string(name);
    }

    private const uint GenericAll = 0x10000000, KillOnJobClose = 0x2000, CreateSuspended = 0x4, CreateUnicodeEnvironment = 0x400;

    [StructLayout(LayoutKind.Sequential)]
    private struct JobExtendedLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint BasicLimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, Reserved2;
        public nint Reserved3, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation { public nint Process, Thread; public int ProcessId, ThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint attributes);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetProcessWindowStation();
    [DllImport("user32.dll", SetLastError = true)]
    private static extern unsafe bool GetUserObjectInformationW(nint handle, int index, char* info, int length, out int needed);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateJobObjectW(nint attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(nint job, int infoClass, ref JobExtendedLimits info, int length);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(nint job, uint exitCode);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, string? commandLine, nint processAttributes, nint threadAttributes,
        bool inheritHandles, uint flags, string environment, string? directory, ref StartupInfo startup, out ProcessInformation info);
    [DllImport("kernel32.dll")]
    private static extern uint ResumeThread(nint thread);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(nint handle, uint milliseconds);
    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(nint process, out uint code);
    [DllImport("kernel32.dll")]
    private static extern bool TerminateProcess(nint process, uint code);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
