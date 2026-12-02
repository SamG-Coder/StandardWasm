namespace StandardWasm.ReferenceTraces;

/// <summary>RadioButton: groups in a GroupBox and a Panel, mouse selection and arrow-key navigation.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 400 RadioButton")
    {
        SuspendLayout();
        var colors = new GroupBox { Name = "colors", Text = "Color", Location = new Point(12, 8), Size = new Size(130, 108), TabIndex = 0 };
        var red = new RadioButton { Name = "red", Text = "Red", Checked = true, AutoSize = true, Location = new Point(12, 22) };
        var green = new RadioButton { Name = "green", Text = "Green", AutoSize = true, Location = new Point(12, 48) };
        var blue = new RadioButton { Name = "blue", Text = "Blue", AutoSize = true, Location = new Point(12, 74) };
        colors.Controls.AddRange([red, green, blue]);
        var sizes = new Panel { Name = "sizes", Location = new Point(150, 8), Size = new Size(130, 108), BorderStyle = BorderStyle.FixedSingle, TabIndex = 1 };
        var small = new RadioButton { Name = "small", Text = "Small", AutoSize = true, Location = new Point(8, 8) };
        var large = new RadioButton { Name = "large", Text = "Large", AutoSize = true, Location = new Point(8, 34) };
        var push = new RadioButton { Name = "pushlike", Text = "Push", Appearance = Appearance.Button, Size = new Size(80, 27), Location = new Point(8, 62) };
        sizes.Controls.AddRange([small, large, push]);
        Controls.AddRange([colors, sizes]);
        foreach (var radio in new[] { red, green, blue, small, large, push })
            radio.CheckedChanged += (_, _) => TraceLog.Write("CheckedChanged", radio, TraceLog.Field("checked", radio.Checked));
        Finish(292, 126);
    }
}
