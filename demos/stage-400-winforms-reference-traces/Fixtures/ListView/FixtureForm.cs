namespace StandardWasm.ReferenceTraces;

/// <summary>ListView: Details view with columns, item click, arrow keys, check boxes.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly ListView view;

    public FixtureForm() : base("Stage 400 ListView")
    {
        SuspendLayout();
        view = new ListView
        {
            Name = "view", View = View.Details, FullRowSelect = true, CheckBoxes = true, HideSelection = false,
            Location = new Point(12, 12), Size = new Size(276, 120), TabIndex = 0
        };
        view.Columns.Add("Name", 120);
        view.Columns.Add("Size", 60, HorizontalAlignment.Right);
        view.Columns.Add("Kind", 70);
        foreach (var (name, size, kind) in new[] { ("readme", "2 KB", "Text"), ("logo", "14 KB", "Image"), ("setup", "880 KB", "Program"), ("notes", "1 KB", "Text") })
            view.Items.Add(new ListViewItem([name, size, kind]) { Name = name });
        Controls.Add(view);
        view.SelectedIndexChanged += (_, _) => TraceLog.Write("SelectedIndexChanged", view,
            TraceLog.Field("selected", string.Join(";", view.SelectedItems.Cast<ListViewItem>().Select(item => item.Text))));
        view.ItemChecked += (_, e) => TraceLog.Write("ItemChecked", view, TraceLog.Field("item", e.Item.Text) + "," + TraceLog.Field("checked", e.Item.Checked));
        view.ColumnClick += (_, e) => TraceLog.Write("ColumnClick", view, TraceLog.Field("column", e.Column));
        Finish(300, 144);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        for (int i = 0; i < view.Items.Count; i++)
        {
            yield return ("view.item" + TraceLog.Number(i), ToClient(view, view.GetItemRect(i, ItemBoundsPortion.Label)));
            yield return ("view.check" + TraceLog.Number(i), ToClient(view, view.GetItemRect(i, ItemBoundsPortion.Icon)));
        }
    }
}
