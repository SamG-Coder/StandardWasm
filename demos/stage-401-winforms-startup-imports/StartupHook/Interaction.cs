using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

// Stage 401 interaction script (#329, lane F). After the first idle the hook drives the Stage 72
// reference form through three steps, one per Application.Idle, and records which entries each step
// binds. Every input is a message the hook posts with PostMessageW from inside the app process to the
// app's own windows: no SendInput, no cursor or keyboard state, nothing from or to the input desktop.
//
//   type   WM_CHAR 'A' 'd' 'a' to the "name" TextBox       confirmed by TextChanged three times
//   click  WM_LBUTTONDOWN/UP at the "submit" button centre  confirmed by Click and preview "Hello, Ada"
//   close  WM_CLOSE to the form                            confirmed by FormClosed
//
// A step whose confirmation does not arrive within 5 s writes {error} and exits non-zero, so a recording
// never contains a step that did not happen. The trace is written at ProcessExit, after Main returns.
// The hook reaches WinForms only through reflection, so the first-idle mode loads nothing extra.
internal static unsafe partial class StartupHook
{
    private const uint WM_CHAR = 0x0102, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_CLOSE = 0x0010;
    private const int MK_LBUTTON = 1;
    private const int StepTimeoutMs = 5000;

    private static object? form, name, submit, preview;
    private static int step, textChanges, clicked, closed;
    private static Timer? deadline;

    private static void StartInteraction()
    {
        var openForms = (System.Collections.IEnumerable)Type.GetType("System.Windows.Forms.Application, System.Windows.Forms", true)!
            .GetProperty("OpenForms")!.GetValue(null)!;
        foreach (object open in openForms) { form = open; break; }
        if (form == null) Fail("No open form at the first idle.");
        name = FindControl("name");
        submit = FindControl("submit");
        preview = FindControl("preview");
        Subscribe(name!, "TextChanged", () => { textChanges++; Marker("event:TextChanged"); });
        Subscribe(submit!, "Click", () => { clicked++; Marker("event:Click"); });
        Subscribe(form!, "FormClosed", () => { closed++; Marker("event:FormClosed"); });
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { deadline?.Dispose(); Marker("process-exit"); Finish(); };
        Type.GetType("System.Windows.Forms.Application, System.Windows.Forms", true)!
            .GetEvent("Idle")!.AddEventHandler(null, new EventHandler(OnInteractionIdle));
        Advance();
    }

    // Each idle checks the current step's confirmation and, once it holds, posts the next step.
    private static void OnInteractionIdle(object? sender, EventArgs e)
    {
        bool confirmed = step switch
        {
            1 => textChanges == 3 && Text(name!) == "Ada",
            2 => clicked == 1 && Text(preview!) == "Hello, Ada",
            _ => false
        };
        if (confirmed) Advance();
    }

    private static void Advance()
    {
        step++;
        deadline?.Dispose();
        int expected = step;
        deadline = new Timer(_ => { if (step == expected && closed == 0) Fail("Step " + expected + " was not confirmed within 5 s."); },
            null, StepTimeoutMs, Timeout.Infinite);
        switch (step)
        {
            case 1:
                Marker("step:type");
                foreach (char c in "Ada") Post(Handle(name!), WM_CHAR, c, 0);
                break;
            case 2:
                Marker("step:click");
                var size = (System.Drawing.Size)submit!.GetType().GetProperty("ClientSize")!.GetValue(submit)!;
                nint point = (size.Height / 2 << 16) | (size.Width / 2 & 0xffff);
                Post(Handle(submit), WM_LBUTTONDOWN, MK_LBUTTON, point);
                Post(Handle(submit), WM_LBUTTONUP, 0, point);
                break;
            case 3:
                Marker("step:close");
                Post(Handle(form!), WM_CLOSE, 0, 0);
                break;
        }
    }

    private static object FindControl(string controlName)
    {
        object controls = form!.GetType().GetProperty("Controls")!.GetValue(form)!;
        var found = (Array)controls.GetType().GetMethod("Find")!.Invoke(controls, new object[] { controlName, true })!;
        if (found.Length != 1) Fail("Expected one control named " + controlName + ", found " + found.Length + ".");
        return found.GetValue(0)!;
    }

    // One (object, EventArgs) method serves EventHandler and FormClosedEventHandler alike: binding a
    // MethodInfo accepts a less derived parameter type (contravariance), so no WinForms type is named
    // here. The name-based CreateDelegate overload requires an exact signature and rejects that.
    private static void Subscribe(object target, string eventName, Action handler)
    {
        EventInfo info = target.GetType().GetEvent(eventName)!;
        var callback = new Callback(handler);
        MethodInfo run = typeof(Callback).GetMethod(nameof(Callback.Run))!;
        info.AddEventHandler(target, Delegate.CreateDelegate(info.EventHandlerType!, callback, run));
    }

    private sealed class Callback(Action handler)
    {
        public void Run(object? sender, EventArgs args) => handler();
    }

    private static string Text(object control) => (string)control.GetType().GetProperty("Text")!.GetValue(control)!;
    private static nint Handle(object control) => (nint)control.GetType().GetProperty("Handle")!.GetValue(control)!;

    private static void Post(nint window, uint message, nint wParam, nint lParam)
    {
        if (!PostMessageW(window, message, wParam, lParam)) Fail("PostMessageW failed for message 0x" + message.ToString("x"));
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
}
