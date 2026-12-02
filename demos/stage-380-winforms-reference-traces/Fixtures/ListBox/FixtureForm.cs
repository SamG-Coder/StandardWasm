namespace StandardWasm.ReferenceTraces;

/// <summary>ListBox: item click, arrow keys, multi-extended selection with a CheckedListBox beside it.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly ListBox single;
    private readonly CheckedListBox checks;

    public FixtureForm() : base("Stage 380 ListBox")
    {
        SuspendLayout();
        single = new ListBox { Name = "single", Location = new Point(12, 12), Size = new Size(130, 94), IntegralHeight = false, TabIndex = 0 };
        single.Items.AddRange(["Apple", "Banana", "Cherry", "Damson", "Elder", "Fig", "Grape"]);
        checks = new CheckedListBox { Name = "checks", Location = new Point(152, 12), Size = new Size(130, 94), IntegralHeight = false, CheckOnClick = true, TabIndex = 1 };
        checks.Items.AddRange(["North", "East", "South", "West"]);
        Controls.AddRange([single, checks]);
        single.SelectedIndexChanged += (_, _) => TraceLog.Write("SelectedIndexChanged", single,
            TraceLog.Field("index", single.SelectedIndex) + "," + TraceLog.Field("top", single.TopIndex));
        checks.SelectedIndexChanged += (_, _) => TraceLog.Write("SelectedIndexChanged", checks, TraceLog.Field("index", checks.SelectedIndex));
        checks.ItemCheck += (_, e) => TraceLog.Write("ItemCheck", checks, TraceLog.Field("index", e.Index) + "," + TraceLog.Field("state", (int)e.NewValue));
        Finish(294, 118);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        for (int i = 0; i < 3; i++) yield return ("single.item" + TraceLog.Number(i), ToClient(single, single.GetItemRectangle(i)));
        for (int i = 0; i < 4; i++) yield return ("checks.item" + TraceLog.Number(i), ToClient(checks, checks.GetItemRectangle(i)));
    }
}
