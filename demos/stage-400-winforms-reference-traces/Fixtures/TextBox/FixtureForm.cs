namespace StandardWasm.ReferenceTraces;

/// <summary>TextBox: MaxLength, Backspace, multiline Enter, Tab out of a multiline box, password masking.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 400 TextBox")
    {
        SuspendLayout();
        var single = new TextBox { Name = "single", MaxLength = 8, Location = new Point(12, 12), Size = new Size(160, 23), TabIndex = 0 };
        var multi = new TextBox
        {
            Name = "multi", Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical,
            Location = new Point(12, 42), Size = new Size(160, 60), TabIndex = 1
        };
        var password = new TextBox { Name = "password", UseSystemPasswordChar = true, Location = new Point(12, 110), Size = new Size(160, 23), TabIndex = 2 };
        var readOnly = new TextBox { Name = "readonly", ReadOnly = true, Text = "Read only", Location = new Point(180, 12), Size = new Size(110, 23), TabIndex = 3 };
        Controls.AddRange([single, multi, password, readOnly]);
        foreach (var box in new[] { single, multi, password, readOnly })
            box.TextChanged += (_, _) => TraceLog.Write("TextChanged", box,
                TraceLog.Field("text", box.Text) + "," + TraceLog.Field("caret", box.SelectionStart));
        Finish(300, 145);
    }
}
