namespace StandardWasm.ReferenceTraces;

/// <summary>StatusStrip: spring and fixed status labels, a progress bar, text updates from a button.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly StatusStrip status;

    public FixtureForm() : base("Stage 400 StatusStrip")
    {
        SuspendLayout();
        status = new StatusStrip { Name = "status", SizingGrip = true };
        var message = new ToolStripStatusLabel { Name = "message", Text = "Ready", Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        var progress = new ToolStripProgressBar { Name = "progress", Maximum = 4, Size = new Size(80, 16) };
        var position = new ToolStripStatusLabel { Name = "position", Text = "Ln 1", BorderSides = ToolStripStatusLabelBorderSides.Left };
        status.Items.AddRange([message, progress, position]);
        var step = new Button { Name = "step", Text = "Step", Location = new Point(12, 12), Size = new Size(80, 27) };
        Controls.AddRange([step, status]);
        int steps = 0;
        step.Click += (_, _) =>
        {
            steps++;
            progress.Value = Math.Min(steps, 4);
            message.Text = "Step " + TraceLog.Number(steps) + " of 4";
            position.Text = "Ln " + TraceLog.Number(steps + 1);
            TraceLog.Write("StatusUpdated", status, TraceLog.Rectangle("message", message.Bounds) + "," +
                TraceLog.Rectangle("progress", progress.Bounds) + "," + TraceLog.Rectangle("position", position.Bounds) + "," +
                TraceLog.Field("value", progress.Value));
        };
        Finish(300, 90);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        foreach (ToolStripItem item in status.Items) yield return ("status." + item.Name, ToClient(status, item.Bounds));
    }
}
