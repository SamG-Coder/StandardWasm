namespace StandardWasm.ReferenceTraces;

/// <summary>ComboBox: keyboard selection in a DropDownList and typing into an editable DropDown.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 380 ComboBox")
    {
        SuspendLayout();
        var list = new ComboBox { Name = "list", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(12, 12), Size = new Size(150, 23), TabIndex = 0 };
        list.Items.AddRange(["Alpha", "Beta", "Gamma", "Delta"]);
        list.SelectedIndex = 0;
        var edit = new ComboBox { Name = "edit", DropDownStyle = ComboBoxStyle.DropDown, Location = new Point(12, 44), Size = new Size(150, 23), TabIndex = 1 };
        edit.Items.AddRange(["One", "Two", "Three"]);
        var simple = new ComboBox { Name = "simple", DropDownStyle = ComboBoxStyle.Simple, Location = new Point(176, 12), Size = new Size(110, 90), TabIndex = 2 };
        simple.Items.AddRange(["Red", "Green", "Blue"]);
        Controls.AddRange([list, edit, simple]);
        foreach (var box in new[] { list, edit, simple })
        {
            box.SelectedIndexChanged += (_, _) => TraceLog.Write("SelectedIndexChanged", box,
                TraceLog.Field("index", box.SelectedIndex) + "," + TraceLog.Field("text", box.Text));
            box.TextChanged += (_, _) => TraceLog.Write("TextChanged", box, TraceLog.Field("text", box.Text));
        }
        Finish(300, 112);
    }
}
