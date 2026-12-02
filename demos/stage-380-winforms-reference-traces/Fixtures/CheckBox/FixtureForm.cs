namespace StandardWasm.ReferenceTraces;

/// <summary>CheckBox: mouse and Space toggles, a three-state cycle and a pushbutton appearance.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 380 CheckBox")
    {
        SuspendLayout();
        var plain = new CheckBox { Name = "plain", Text = "Plain", AutoSize = true, Location = new Point(12, 12), TabIndex = 0 };
        var three = new CheckBox { Name = "three", Text = "Three state", ThreeState = true, AutoSize = true, Location = new Point(12, 40), TabIndex = 1 };
        var push = new CheckBox { Name = "push", Text = "Push", Appearance = Appearance.Button, Size = new Size(80, 27), Location = new Point(12, 68), TabIndex = 2 };
        var right = new CheckBox { Name = "right", Text = "Right aligned", CheckAlign = ContentAlignment.MiddleRight, Checked = true, AutoSize = true, Location = new Point(140, 12), TabIndex = 3 };
        Controls.AddRange([plain, three, push, right]);
        foreach (var box in new[] { plain, three, push, right })
        {
            box.CheckedChanged += (_, _) => TraceLog.Write("CheckedChanged", box, TraceLog.Field("checked", box.Checked));
            box.CheckStateChanged += (_, _) => TraceLog.Write("CheckStateChanged", box, TraceLog.Field("state", (int)box.CheckState));
        }
        Finish(280, 108);
    }
}
