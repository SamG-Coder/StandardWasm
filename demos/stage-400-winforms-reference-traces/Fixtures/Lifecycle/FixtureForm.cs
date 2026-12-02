namespace StandardWasm.ReferenceTraces;

/// <summary>
/// The lifecycle fixture: typing into a TextBox, a click that changes a Label,
/// a click that resizes the form, and closing it.
/// </summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 400 Lifecycle")
    {
        SuspendLayout();
        var prompt = new Label { Name = "prompt", Text = "Name", Location = new Point(12, 15), AutoSize = true };
        var name = new TextBox { Name = "name", Location = new Point(60, 12), Size = new Size(160, 23), TabIndex = 0 };
        var apply = new Button { Name = "apply", Text = "Apply", Location = new Point(228, 11), Size = new Size(75, 25), TabIndex = 1 };
        var grow = new Button { Name = "grow", Text = "Grow", Location = new Point(228, 42), Size = new Size(75, 25), TabIndex = 2 };
        var status = new Label { Name = "status", Text = "Ready", Location = new Point(12, 47), AutoSize = true };
        Controls.AddRange([prompt, name, apply, grow, status]);
        AcceptButton = apply;

        name.TextChanged += (_, _) => TraceLog.Write("TextChanged", name, TraceLog.Field("text", name.Text));
        status.TextChanged += (_, _) => TraceLog.Write("TextChanged", status, TraceLog.Field("text", status.Text));
        apply.Click += (_, _) => status.Text = "Hello, " + name.Text.Trim();
        grow.Click += (_, _) => ClientSize = new Size(ClientSize.Width + LogicalToDeviceUnits(40), ClientSize.Height + LogicalToDeviceUnits(20));
        Finish(320, 80);
    }
}
