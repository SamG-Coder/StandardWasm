using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Stage 401 (#329, lane F). A startup hook that records, in order, every native entry the CLR binds
// for the app from the moment the hook runs (just before Main) to WinForms' first Application.Idle.
//
// How: CoreCLR resolves each P/Invoke target (DllImport, LibraryImport and CsWin32 stubs alike) and
// each NativeLibrary.GetExport through GetProcAddress, once per entry. The hook redirects coreclr.dll's
// import-table slot for GetProcAddress to Logger, which forwards to the real function and appends one
// record to a preallocated native buffer. Logger allocates nothing, takes no lock and calls no
// P/Invoke, because it runs while the runtime is in the middle of binding a stub. Records are decoded
// (module handles to file names) only at the first idle, then written as JSON, and the process exits.
//
// Markers interleave assembly loads and the first idle with the bindings, so a reader can see where
// System.Windows.Forms loaded and where the trace stops. Subscribing to Application.Idle needs the
// WinForms Application type and the UI thread's ThreadContext a little earlier than the app itself
// would create them; the "idle-subscribed" marker shows exactly where that happens.
internal static unsafe partial class StartupHook
{
    private const int Capacity = 8 << 20;
    private const ushort OrdinalTag = 0xffff, MarkerTag = 0xfffe;
    private const byte Complete = 0x80;

    private static byte* buffer;
    private static int cursor;
    private static delegate* unmanaged[Stdcall]<nint, nint, nint> original;
    private static int idleSeen;
    private static string output = "";
    private static readonly System.Collections.Generic.List<nint> patchedSlots = new();

    public static void Initialize()
    {
        output = Environment.GetEnvironmentVariable("STANDARDWASM_TRACE_OUT")
            ?? throw new InvalidOperationException("STANDARDWASM_TRACE_OUT is not set.");
        buffer = (byte*)NativeMemory.AllocZeroed(Capacity);
        // Bind and JIT everything the logger and the decoder use before the slot is patched.
        RuntimeHelpers.PrepareMethod(typeof(StartupHook).GetMethod(nameof(Logger), BindingFlags.NonPublic | BindingFlags.Static)!.MethodHandle);
        ModuleName(GetModuleHandleW("kernel32.dll"));
        // The interaction script's own P/Invoke binds here, before the patch, so the trace never shows the
        // hook's PostMessageW stub as the app's. Each stub binds separately, so this hides none of the app's.
        Marshal.Prelink(typeof(StartupHook).GetMethod(nameof(PostMessageW), BindingFlags.NonPublic | BindingFlags.Static)!);
        nint coreclr = GetModuleHandleW("coreclr.dll");
        if (coreclr == 0) Fail("coreclr.dll is not loaded.");
        int patched = PatchImport(coreclr, "GetProcAddress");
        if (patched == 0) Fail("coreclr.dll imports no GetProcAddress slot.");
        Marker("hook-installed:" + patched);
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
        {
            string name = args.LoadedAssembly.GetName().Name ?? "";
            Marker("assembly:" + name);
            if (name == "System.Windows.Forms") SubscribeIdle(args.LoadedAssembly);
        };
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static nint Logger(nint module, nint name)
    {
        nint result = original(module, name);
        // Record: module handle (8), found (1), length or tag (2), then the name bytes or ordinal (2).
        bool ordinal = (nuint)name >> 16 == 0;
        int length = 0;
        if (!ordinal) while (((byte*)name)[length] != 0 && length < 1024) length++;
        int size = 11 + (ordinal ? 2 : length);
        int at = Interlocked.Add(ref cursor, size) - size;
        if (at + size > Capacity) return result;
        byte* record = buffer + at;
        *(long*)record = module;
        *(ushort*)(record + 9) = ordinal ? OrdinalTag : (ushort)length;
        if (ordinal) *(ushort*)(record + 11) = (ushort)name;
        else Buffer.MemoryCopy((void*)name, record + 11, length, length);
        // Written last: bit 7 marks the record complete for the decoder, bit 0 says the entry was found.
        Volatile.Write(ref record[8], (byte)(Complete | (result != 0 ? 1 : 0)));
        return result;
    }

    private static void Marker(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        int size = 11 + bytes.Length;
        int at = Interlocked.Add(ref cursor, size) - size;
        if (at + size > Capacity) return;
        byte* record = buffer + at;
        // A marker stores its byte length in the 8-byte module field and MarkerTag as its tag.
        *(long*)record = bytes.Length;
        *(ushort*)(record + 9) = MarkerTag;
        fixed (byte* source = bytes) Buffer.MemoryCopy(source, record + 11, bytes.Length, bytes.Length);
        Volatile.Write(ref record[8], Complete);
    }

    private static void SubscribeIdle(Assembly winforms)
    {
        Type application = winforms.GetType("System.Windows.Forms.Application", true)!;
        EventInfo idle = application.GetEvent("Idle")!;
        idle.AddEventHandler(null, new EventHandler(OnIdle));
        Marker("idle-subscribed");
    }

    private static void OnIdle(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref idleSeen, 1) != 0) return;
        Marker("first-idle");
        // STANDARDWASM_TRACE_SCRIPT=interaction continues past the first idle (Interaction.cs) and writes
        // the trace when the process exits after the form closes.
        if (Environment.GetEnvironmentVariable("STANDARDWASM_TRACE_SCRIPT") == "interaction") { StartInteraction(); return; }
        Finish();
        Environment.Exit(0);
    }

    // Put the original GetProcAddress back before writing: the runtime may bind more entries while it
    // exits, on threads where calling managed code would fail fast.
    private static void Finish()
    {
        Restore();
        Write();
    }

    private static void Write()
    {
        int end = Math.Min(Volatile.Read(ref cursor), Capacity);
        var entries = new List<string>();
        var modules = new Dictionary<long, string>();
        bool incomplete = false;
        for (int at = 0; at < end;)
        {
            byte* record = buffer + at;
            // Another thread reserved this record but has not finished it; stop here.
            if ((Volatile.Read(ref record[8]) & Complete) == 0) { incomplete = true; break; }
            ushort tag = *(ushort*)(record + 9);
            if (tag == MarkerTag)
            {
                int length = (int)*(long*)record;
                entries.Add("{\"marker\":" + Json(Encoding.UTF8.GetString(record + 11, length)) + "}");
                at += 11 + length;
                continue;
            }
            long module = *(long*)record;
            bool found = (record[8] & 1) == 1;
            string entry;
            if (tag == OrdinalTag) { entry = "#" + *(ushort*)(record + 11); at += 13; }
            else { entry = Encoding.ASCII.GetString(record + 11, tag); at += 11 + tag; }
            if (!modules.TryGetValue(module, out string? file)) modules[module] = file = ModuleName((nint)module);
            entries.Add("{\"module\":" + Json(file) + ",\"entry\":" + Json(entry) + ",\"found\":" + (found ? "true" : "false") + "}");
        }
        var text = new StringBuilder();
        text.Append("{\"pointerSize\":").Append(IntPtr.Size)
            .Append(",\"runtime\":").Append(Json(RuntimeInformation.FrameworkDescription))
            .Append(",\"truncated\":").Append(incomplete || Volatile.Read(ref cursor) > Capacity ? "true" : "false")
            .Append(",\"events\":[\n");
        text.Append(string.Join(",\n", entries)).Append("\n]}\n");
        File.WriteAllText(output, text.ToString());
    }

    // The import slots of `module` that name `function`, redirected to Logger. Returns the count.
    private static int PatchImport(nint module, string function)
    {
        byte* image = (byte*)module;
        byte* nt = image + *(int*)(image + 0x3c);
        byte* optional = nt + 24;
        bool wide = *(ushort*)optional == 0x20b;
        byte* directories = optional + (wide ? 112 : 96);
        int importRva = *(int*)(directories + 8);
        if (importRva == 0) return 0;
        int count = 0, slot = IntPtr.Size;
        delegate* unmanaged[Stdcall]<nint, nint, nint> logger = &Logger;
        for (byte* descriptor = image + importRva; *(int*)(descriptor + 12) != 0; descriptor += 20)
        {
            int names = *(int*)descriptor, thunks = *(int*)(descriptor + 16);
            if (names == 0) names = thunks;
            for (int i = 0; ; i++)
            {
                long value = wide ? *(long*)(image + names + i * slot) : *(uint*)(image + names + i * slot);
                if (value == 0) break;
                bool byOrdinal = wide ? value < 0 : (value & 0x80000000) != 0;
                if (byOrdinal) continue;
                string name = Marshal.PtrToStringAnsi((nint)(image + (int)value + 2))!;
                if (name != function) continue;
                nint* target = (nint*)(image + thunks + i * slot);
                if (!VirtualProtect((nint)target, (nuint)slot, 0x04, out uint previous)) Fail("VirtualProtect failed.");
                if (original == null) original = (delegate* unmanaged[Stdcall]<nint, nint, nint>)*target;
                *target = (nint)logger;
                patchedSlots.Add((nint)target);
                VirtualProtect((nint)target, (nuint)slot, previous, out _);
                count++;
            }
        }
        return count;
    }

    private static void Restore()
    {
        foreach (nint slot in patchedSlots)
        {
            VirtualProtect(slot, (nuint)IntPtr.Size, 0x04, out uint previous);
            *(nint*)slot = (nint)original;
            VirtualProtect(slot, (nuint)IntPtr.Size, previous, out _);
        }
    }

    private static string ModuleName(nint module)
    {
        if (module == 0) return "";
        char* path = stackalloc char[1024];
        int length = GetModuleFileNameW(module, path, 1024);
        return length == 0 ? "0x" + ((long)module).ToString("x") : Path.GetFileName(new string(path, 0, length)).ToLowerInvariant();
    }

    private static string Json(string value)
    {
        var text = new StringBuilder("\"");
        foreach (char c in value)
            text.Append(c switch { '"' => "\\\"", '\\' => "\\\\", < ' ' => "\\u" + ((int)c).ToString("x4"), _ => c.ToString() });
        return text.Append('"').ToString();
    }

    private static void Fail(string message)
    {
        Restore();
        File.WriteAllText(output, "{\"error\":" + Json(message) + "}\n");
        Environment.Exit(3);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint GetModuleHandleW(string name);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetModuleFileNameW(nint module, char* path, int size);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint previous);
}
