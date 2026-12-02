namespace StandardWasm.ReferenceTraces;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        TraceLog.Write("Main", null, TraceLog.Environment());
        ApplicationConfiguration.Initialize();
        var form = new FixtureForm();
        // The "reaches Application.Run" gate is this line.
        TraceLog.Write("Run", null);
        Application.Run(form);
        TraceLog.Write("Exit", null);
    }
}
