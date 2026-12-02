namespace StandardWasm.ReferenceTraces;

/// <summary>Label: AutoSize growth, fixed alignment and border, word wrap under MaximumSize.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 400 Label")
    {
        SuspendLayout();
        var plain = new Label { Name = "plain", Text = "Short", AutoSize = true, Location = new Point(12, 12) };
        var fixedLabel = new Label
        {
            Name = "fixed", Text = "Centered", AutoSize = false, Size = new Size(120, 40), Location = new Point(12, 36),
            TextAlign = ContentAlignment.MiddleCenter, BorderStyle = BorderStyle.FixedSingle
        };
        var wrap = new Label
        {
            Name = "wrap", Text = "A longer caption that wraps inside its maximum width.", AutoSize = true,
            MaximumSize = new Size(140, 0), Location = new Point(144, 36)
        };
        var change = new Button { Name = "change", Text = "Change", Location = new Point(12, 92), Size = new Size(90, 27) };
        Controls.AddRange([plain, fixedLabel, wrap, change]);
        foreach (var label in new[] { plain, fixedLabel, wrap })
            label.SizeChanged += (_, _) => TraceLog.Write("SizeChanged", label, TraceLog.Rectangle("bounds", label.Bounds));
        bool longer = false;
        change.Click += (_, _) =>
        {
            longer = !longer;
            plain.Text = longer ? "A much longer automatically sized caption" : "Short";
            fixedLabel.Text = longer ? "Left" : "Centered";
            fixedLabel.TextAlign = longer ? ContentAlignment.TopLeft : ContentAlignment.MiddleCenter;
            wrap.Text = longer ? "Short now." : "A longer caption that wraps inside its maximum width.";
        };
        Finish(300, 130);
    }
}
