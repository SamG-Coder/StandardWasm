using System;
using System.Reflection;
using System.Threading;

// A DOTNET_STARTUP_HOOKS assembly for scripts/winforms-startup-methods.mjs (#329). It ends the unchanged WinForms
// app a fixed time after the first Application.Idle, when startup is done and the form is shown, so the JIT
// method list covers everything executed from Main until the message loop first goes idle. The app's own files
// are unchanged. STANDARDWASM_IDLE_EXIT_MS sets the delay (default 5000).
internal static class StartupHook
{
    private static int armed;

    public static void Initialize()
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) => Attach(args.LoadedAssembly);
        foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) Attach(loaded);
    }

    private static void Attach(Assembly assembly)
    {
        if (assembly.GetName().Name != "System.Windows.Forms") return;
        EventInfo? idle = assembly.GetType("System.Windows.Forms.Application")?.GetEvent("Idle");
        if (idle == null) return;
        idle.AddEventHandler(null, new EventHandler(OnIdle));
    }

    private static void OnIdle(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref armed, 1) != 0) return;
        int delay = int.TryParse(Environment.GetEnvironmentVariable("STANDARDWASM_IDLE_EXIT_MS"), out int ms) ? ms : 5000;
        var timer = new Thread(() => { Thread.Sleep(delay); Environment.Exit(0); }) { IsBackground = true };
        timer.Start();
    }
}
