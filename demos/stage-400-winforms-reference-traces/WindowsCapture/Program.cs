using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

// Stage 400 Windows capture. Launches an unchanged fixture apphost, collects
// its stdout trace, replays the fixture's input script and captures the
// client area.
//
// Input is delivered as posted window messages (WM_LBUTTONDOWN/UP to the
// child under the point, WM_KEYDOWN/UP to the thread's focus window) rather
// than SendInput. Posted messages need no foreground activation and never
// move the real cursor, so a capture does not take over the desktop of the
// person using this machine. They still pass through the application's own
// message loop, TranslateMessage and WinForms preprocessing, as hardware input
// does. WinForms checks WindowFromPoint before raising Click, so the form is
// raised to the top of the z-order without activating it.
internal static class Program
{
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(15);
    // Starting the runtime is the slow part when the machine is busy, so it gets its own budget.
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--describe")
        {
            Console.WriteLine(DescribeMethod(args[1], int.Parse(args[2])));
            return 0;
        }
        if (args.Length != 3) throw new ArgumentException("Usage: WindowsCapture <apphost.exe> <script.json> <output directory>");
        string exe = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[2]);
        var script = JsonNode.Parse(File.ReadAllText(args[1]))!["steps"]!.AsArray();
        Directory.CreateDirectory(output);
        // Coordinates below are physical; per-monitor awareness keeps them unvirtualized.
        SetProcessDpiAwarenessContext(-4);

        var trace = new Trace();
        using var app = Process.Start(new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8
        }) ?? throw new InvalidOperationException("Could not start " + exe);
        app.OutputDataReceived += (_, e) => { if (e.Data != null) trace.Add(e.Data); };
        app.BeginOutputReadLine();

        var captures = new JsonObject();
        string? failure = null;
        try
        {
            trace.WaitFor("Shown", null, 1, 0, StartupTimeout);
            nint form = FindProcessWindow(app.Id);
            SetWindowPos(form, -1, 0, 0, 0, 0, NoMove | NoSize | NoActivate);
            foreach (JsonNode? step in script) Perform(step!.AsObject(), form, trace, output, captures);
            if (!app.WaitForExit(10000)) throw new TimeoutException("The fixture did not exit after closing.");
            app.WaitForExit();
        }
        catch (Exception error)
        {
            failure = error.Message;
        }
        finally
        {
            if (!app.HasExited)
            {
                app.Kill();
                app.WaitForExit();
            }
        }

        File.WriteAllLines(Path.Combine(output, "trace.jsonl"), trace.Lines);
        var report = new JsonObject
        {
            ["exe"] = Path.GetFileName(exe),
            ["exeSha256"] = Hash(exe),
            ["entrySha256"] = File.Exists(Path.ChangeExtension(exe, ".dll")) ? Hash(Path.ChangeExtension(exe, ".dll")) : null,
            ["exitCode"] = app.ExitCode,
            ["captures"] = captures,
            ["failure"] = failure
        };
        File.WriteAllText(Path.Combine(output, "capture.json"), report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        if (failure != null)
        {
            Console.Error.WriteLine(Path.GetFileName(exe) + ": " + failure);
            return 1;
        }
        Console.WriteLine(Path.GetFileName(exe) + ": " + trace.Lines.Count + " trace lines, exit " + app.ExitCode);
        return 0;
    }

    private static void Perform(JsonObject step, nint form, Trace trace, string output, JsonObject captures)
    {
        int mark = trace.Count;
        if (step["wait"] is JsonNode wait)
        {
            trace.WaitFor(wait.GetValue<string>(), null, 1, 0, StepTimeout);
            return;
        }
        if (step["dialog"] != null)
        {
            WaitForDialog(form);
            return;
        }
        if (step["capture"] is JsonNode capture)
        {
            string name = capture.GetValue<string>();
            string file = Path.Combine(output, name + ".png");
            CaptureClient(form, file);
            captures[name] = new JsonObject { ["file"] = name + ".png", ["sha256"] = Hash(file) };
            return;
        }
        if (step["click"] is JsonNode click)
        {
            Settle(form);
            Rectangle bounds = trace.Bounds(click.GetValue<string>());
            var point = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
            if (step["at"] is JsonArray at) point = new Point(bounds.X + at[0]!.GetValue<int>(), bounds.Y + at[1]!.GetValue<int>());
            Click(form, point, step["double"]?.GetValue<bool>() == true);
        }
        else if (step["type"] is JsonNode type)
        {
            foreach (char c in type.GetValue<string>())
            {
                Key(form, trace, CharacterKey(c), step.ContainsKey("down") ? step["down"]?.GetValue<string>() : "KeyDown");
            }
        }
        else if (step["key"] is JsonNode key)
        {
            // A key the form consumes before KeyDown (Tab, a dialog Enter) names the event that shows
            // it arrived. "down": null is a key with no traced effect (moving between message box
            // buttons); the driver then only waits for the UI thread to finish handling it.
            string? down = step.ContainsKey("down") ? step["down"]?.GetValue<string>() : "KeyDown";
            Key(form, trace, NamedKey(key.GetValue<string>()), down);
        }
        else if (step["close"] != null)
        {
            // The same request as the caption close button: WM_SYSCOMMAND SC_CLOSE leads to WM_CLOSE.
            PostMessage(form, 0x0112, 0xF060, 0);
        }
        else throw new InvalidOperationException("Unknown script step " + step.ToJsonString());

        // A step without "until" produces no traced event (a click on a disabled control);
        // the next step's wait orders it, because posted messages are handled in order.
        if (step["until"] == null) return;
        string[] until = step["until"]!.GetValue<string>().Split(':');
        trace.WaitFor(until[0], until.Length > 1 ? until[1] : null, step["count"]?.GetValue<int>() ?? 1, mark, StepTimeout);
    }

    private static void Click(nint form, Point client, bool twice)
    {
        var screen = client;
        ClientToScreen(form, ref screen);
        nint target = form;
        // Descend to the deepest visible, enabled child under the point, as hardware hit
        // testing does: a disabled child passes the click to its parent.
        while (true)
        {
            var local = screen;
            ScreenToClient(target, ref local);
            nint child = ChildWindowFromPointEx(target, local, 0x0001 | 0x0002 | 0x0004);
            if (child == 0 || child == target) break;
            target = child;
        }
        var point = screen;
        ScreenToClient(target, ref point);
        nint position = (point.Y << 16) | (point.X & 0xFFFF);
        PostMessage(target, 0x0201, 1, position);
        PostMessage(target, 0x0202, 0, position);
        if (twice)
        {
            PostMessage(target, 0x0203, 1, position);
            PostMessage(target, 0x0202, 0, position);
        }
    }

    /// <summary>
    /// Posts WM_KEYDOWN, waits until the application has handled it, then posts
    /// WM_KEYUP. TranslateMessage posts WM_CHAR before the key-down is
    /// dispatched, so KeyDown, KeyPress and KeyUp arrive in hardware order.
    /// </summary>
    private static void Key(nint form, Trace trace, int virtualKey, string? down)
    {
        int mark = trace.Count;
        nint scan = (nint)MapVirtualKey((uint)virtualKey, 0) << 16;
        // F10 arrives as a system key (WM_SYSKEYDOWN/UP), as it does from the keyboard.
        bool system = virtualKey == 0x79;
        Settle(form);
        PostMessage(FocusWindow(form), system ? 0x0104u : 0x0100u, (nuint)virtualKey, 1 | scan);
        if (down != null)
        {
            string[] parts = down.Split(':');
            trace.WaitFor(parts[0], parts.Length > 1 ? parts[1] : null, 1, mark, StepTimeout);
        }
        Settle(form);
        // The key-up goes to whichever window has focus now, as hardware input does after Tab.
        PostMessage(FocusWindow(form), system ? 0x0105u : 0x0101u, (nuint)virtualKey, unchecked((nint)0xC0000001) | scan);
        Settle(form);
    }

    /// <summary>
    /// Returns once the UI thread has finished the message it was dispatching.
    /// A sent message is delivered only when the thread next asks for messages,
    /// so this orders the driver after, for example, the native SetFocus that
    /// WinForms performs after raising Enter.
    /// </summary>
    private static void Settle(nint form)
    {
        if (SendMessageTimeout(form, 0, 0, 0, 0x0002, 10000, out _) == 0)
            throw new TimeoutException("The fixture's UI thread did not respond.");
    }

    /// <summary>
    /// Waits until a modal window owned by the form is visible and holds the
    /// keyboard focus. The common file dialog builds its contents after its
    /// modal loop starts, so the first message a script sends must wait for it.
    /// </summary>
    private static void WaitForDialog(nint form)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < StepTimeout)
        {
            Settle(form);
            nint focus = FocusWindow(form);
            nint root = GetAncestor(focus, 2);
            if (root != 0 && root != form && GetWindow(root, 4) == form && IsWindowVisible(root)) return;
            Thread.Sleep(50);
        }
        throw new TimeoutException("No dialog owned by the form took the focus.");
    }

    private static nint FocusWindow(nint form)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        uint thread = GetWindowThreadProcessId(form, out _);
        return GetGUIThreadInfo(thread, ref info) && info.Focus != 0 ? info.Focus : form;
    }

    // Scripts use lowercase letters, digits, space and period so that no modifier state is needed.
    private static int CharacterKey(char c) =>
        c is >= 'a' and <= 'z' ? c - 'a' + 'A' :
        c is >= '0' and <= '9' || c == ' ' ? c :
        c == '.' ? 0xBE :
        throw new InvalidOperationException("Script text may contain lowercase letters, digits, spaces and periods only.");

    private static int NamedKey(string name) => name switch
    {
        "Enter" => 0x0D, "Tab" => 0x09, "Space" => 0x20, "Back" => 0x08, "Escape" => 0x1B,
        "Left" => 0x25, "Up" => 0x26, "Right" => 0x27, "Down" => 0x28, "Home" => 0x24, "End" => 0x23,
        "Delete" => 0x2E, "F4" => 0x73, "F10" => 0x79,
        _ => throw new InvalidOperationException("Unknown key " + name)
    };

    private static void CaptureClient(nint form, string file)
    {
        GetClientRect(form, out Rect client);
        using var image = new Bitmap(client.Right, client.Bottom);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            // PW_CLIENTONLY | PW_RENDERFULLCONTENT: the client area as composed, even when occluded.
            bool printed = PrintWindow(form, dc, 3);
            graphics.ReleaseHdc(dc);
            if (!printed) throw new InvalidOperationException("PrintWindow failed.");
        }
        image.Save(file, ImageFormat.Png);
    }

    private static nint FindProcessWindow(int processId)
    {
        nint result = 0;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner != (uint)processId || !IsWindowVisible(window)) return true;
            result = window;
            return false;
        }, 0);
        return result != 0 ? result : throw new InvalidOperationException("The fixture window was not found.");
    }

    /// <summary>Names a compiler diagnostic's MethodDef row as Namespace.Type::Method.</summary>
    private static string DescribeMethod(string assembly, int row)
    {
        using var stream = File.OpenRead(assembly);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        var method = metadata.GetMethodDefinition(System.Reflection.Metadata.Ecma335.MetadataTokens.MethodDefinitionHandle(row));
        var type = metadata.GetTypeDefinition(method.GetDeclaringType());
        string name = metadata.GetString(type.Name);
        for (var outer = type; outer.GetDeclaringType() is { IsNil: false } declaring; )
        {
            outer = metadata.GetTypeDefinition(declaring);
            name = metadata.GetString(outer.Name) + "+" + name;
            type = outer;
        }
        string space = metadata.GetString(type.Namespace);
        return (space.Length > 0 ? space + "." : "") + name + "::" + metadata.GetString(method.Name);
    }

    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>The trace lines received so far, with waits on matching events.</summary>
    private sealed class Trace
    {
        private readonly List<string> lines = [];
        private readonly List<JsonObject> events = [];

        public List<string> Lines { get { lock (lines) return [.. lines]; } }

        public int Count { get { lock (lines) return events.Count; } }

        public void Add(string line)
        {
            lock (lines)
            {
                lines.Add(line);
                events.Add(JsonNode.Parse(line)!.AsObject());
                Monitor.PulseAll(lines);
            }
        }

        public void WaitFor(string name, string? target, int count, int from, TimeSpan timeout)
        {
            var deadline = Stopwatch.StartNew();
            lock (lines)
            {
                while (true)
                {
                    int seen = events.Skip(from).Count(e => (string?)e["event"] == name && (target == null || (string?)e["target"] == target));
                    if (seen >= count) return;
                    var left = timeout - deadline.Elapsed;
                    if (left <= TimeSpan.Zero) throw new TimeoutException("Timed out waiting for " + name + (target == null ? "" : ":" + target) + " ×" + count + ".");
                    Monitor.Wait(lines, left);
                }
            }
        }

        public Rectangle Bounds(string name)
        {
            lock (lines)
            {
                var layout = events.Last(e => (string?)e["event"] == "Layout");
                var control = layout["controls"]!.AsArray().First(c => (string?)c!["name"] == name)!;
                var b = control["bounds"]!.AsArray();
                return new Rectangle(b[0]!.GetValue<int>(), b[1]!.GetValue<int>(), b[2]!.GetValue<int>(), b[3]!.GetValue<int>());
            }
        }
    }

    private const uint NoSize = 0x0001, NoMove = 0x0002, NoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }

    private delegate bool WindowVisitor(nint window, nint data);

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, nint data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint SendMessageTimeout(nint window, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern nint ChildWindowFromPointEx(nint parent, Point point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
