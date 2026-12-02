namespace StandardWasm.ReferenceTraces;

/// <summary>MenuStrip: drop-downs opened by clicking, keyboard navigation inside them, item activation, a checked item.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly MenuStrip menu;

    public FixtureForm() : base("Stage 380 MenuStrip")
    {
        SuspendLayout();
        menu = new MenuStrip { Name = "menu" };
        var file = new ToolStripMenuItem("&File") { Name = "file" };
        var view = new ToolStripMenuItem("&View") { Name = "view" };
        var open = new ToolStripMenuItem("&Open") { Name = "open", ShortcutKeys = Keys.Control | Keys.O };
        var save = new ToolStripMenuItem("&Save") { Name = "save" };
        var exit = new ToolStripMenuItem("E&xit") { Name = "exit" };
        var wrap = new ToolStripMenuItem("&Word wrap") { Name = "wrap", CheckOnClick = true };
        file.DropDownItems.AddRange([open, save, new ToolStripSeparator(), exit]);
        view.DropDownItems.Add(wrap);
        menu.Items.AddRange([file, view]);
        MainMenuStrip = menu;
        var text = new TextBox { Name = "text", Location = new Point(12, 36), Size = new Size(200, 23) };
        Controls.AddRange([text, menu]);
        menu.MenuActivate += (_, _) => TraceLog.Write("MenuActivate", menu);
        menu.MenuDeactivate += (_, _) => TraceLog.Write("MenuDeactivate", menu);
        foreach (var top in new[] { file, view })
        {
            top.DropDownOpened += (_, _) => TraceLog.Write("DropDownOpened", menu, TraceLog.Field("item", top.Name));
            top.DropDownClosed += (_, _) => TraceLog.Write("DropDownClosed", menu, TraceLog.Field("item", top.Name));
        }
        foreach (var item in new[] { open, save, exit, wrap })
            item.Click += (_, _) => TraceLog.Write("ItemClick", menu, TraceLog.Field("item", item.Name) + "," + TraceLog.Field("checked", item.Checked));
        Finish(260, 72);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        foreach (ToolStripItem item in menu.Items) yield return ("menu." + item.Name, ToClient(menu, item.Bounds));
    }
}
