namespace StandardWasm.ReferenceTraces;

/// <summary>ToolStrip: buttons, a checked toggle button, a separator, a text box item and a label.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly ToolStrip tools;

    public FixtureForm() : base("Stage 400 ToolStrip")
    {
        SuspendLayout();
        tools = new ToolStrip { Name = "tools", GripStyle = ToolStripGripStyle.Hidden };
        var newButton = new ToolStripButton { Name = "new", Text = "New", DisplayStyle = ToolStripItemDisplayStyle.Text };
        var bold = new ToolStripButton { Name = "bold", Text = "Bold", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text };
        var search = new ToolStripTextBox { Name = "search", Size = new Size(90, 23) };
        var count = new ToolStripLabel { Name = "count", Text = "0 items" };
        tools.Items.AddRange([newButton, bold, new ToolStripSeparator(), search, count]);
        var output = new Label { Name = "output", Text = "", Location = new Point(12, 40), AutoSize = true };
        Controls.AddRange([output, tools]);
        int items = 0;
        tools.ItemClicked += (_, e) => TraceLog.Write("ItemClicked", tools, TraceLog.Field("item", e.ClickedItem?.Name));
        newButton.Click += (_, _) => { items++; count.Text = TraceLog.Number(items) + " items"; output.Text = "Created " + TraceLog.Number(items); };
        bold.CheckedChanged += (_, _) => TraceLog.Write("CheckedChanged", tools, TraceLog.Field("item", "bold") + "," + TraceLog.Field("checked", bold.Checked));
        search.TextChanged += (_, _) => TraceLog.Write("TextChanged", tools, TraceLog.Field("item", "search") + "," + TraceLog.Field("text", search.Text));
        output.TextChanged += (_, _) => TraceLog.Write("TextChanged", output, TraceLog.Field("text", output.Text));
        Finish(300, 80);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        foreach (ToolStripItem item in tools.Items)
            if (!string.IsNullOrEmpty(item.Name)) yield return ("tools." + item.Name, ToClient(tools, item.Bounds));
    }
}
