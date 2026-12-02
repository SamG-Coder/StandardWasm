namespace StandardWasm.ReferenceTraces;

/// <summary>SplitContainer: panel layout, programmatic splitter moves, focus across panels.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 380 SplitContainer")
    {
        SuspendLayout();
        var split = new SplitContainer { Name = "split", Dock = DockStyle.Fill, SplitterDistance = 100, SplitterWidth = 6, BorderStyle = BorderStyle.FixedSingle, TabIndex = 0 };
        var widen = new Button { Name = "widen", Text = "Widen", Location = new Point(8, 8), Size = new Size(80, 27), TabIndex = 0 };
        var notes = new TextBox { Name = "notes", Multiline = true, Dock = DockStyle.Fill, TabIndex = 0 };
        var narrow = new Button { Name = "narrow", Text = "Narrow", Dock = DockStyle.Bottom, Height = 27, TabIndex = 1 };
        split.Panel1.Controls.Add(widen);
        split.Panel2.Controls.AddRange([notes, narrow]);
        Controls.Add(split);
        split.SplitterMoved += (_, e) => TraceLog.Write("SplitterMoved", split,
            TraceLog.Field("distance", split.SplitterDistance) + "," + TraceLog.Rectangle("panel2", split.Panel2.Bounds));
        widen.Click += (_, _) => split.SplitterDistance += LogicalToDeviceUnits(40);
        narrow.Click += (_, _) => split.SplitterDistance -= LogicalToDeviceUnits(60);
        notes.SizeChanged += (_, _) => TraceLog.Write("SizeChanged", notes, TraceLog.Rectangle("bounds", notes.Bounds));
        Finish(300, 140);
    }
}
