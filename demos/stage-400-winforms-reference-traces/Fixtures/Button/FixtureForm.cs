namespace StandardWasm.ReferenceTraces;

/// <summary>Button: mouse click, Tab focus, Space and Enter activation, AcceptButton and a disabled button.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 400 Button")
    {
        SuspendLayout();
        int presses = 0;
        var first = new Button { Name = "first", Text = "First", Location = new Point(12, 12), Size = new Size(90, 27), TabIndex = 0 };
        var second = new Button { Name = "second", Text = "Second", Location = new Point(110, 12), Size = new Size(90, 27), TabIndex = 1 };
        var disabled = new Button { Name = "disabled", Text = "Disabled", Location = new Point(208, 12), Size = new Size(90, 27), Enabled = false, TabIndex = 2 };
        var flat = new Button { Name = "flat", Text = "Flat", FlatStyle = FlatStyle.Flat, Location = new Point(12, 48), Size = new Size(90, 27), TabIndex = 3 };
        var auto = new Button { Name = "auto", Text = "Auto sized button", AutoSize = true, Location = new Point(110, 48), TabIndex = 4 };
        Controls.AddRange([first, second, disabled, flat, auto]);
        AcceptButton = second;
        first.Click += (_, _) => first.Text = "First " + TraceLog.Number(++presses);
        Finish(310, 88);
    }
}
