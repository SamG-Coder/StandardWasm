namespace StandardWasm.ReferenceTraces;

/// <summary>TabControl: tab header clicks, Ctrl-free keyboard switching on the strip, focus into a page.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly TabControl tabs;

    public FixtureForm() : base("Stage 380 TabControl")
    {
        SuspendLayout();
        tabs = new TabControl { Name = "tabs", Location = new Point(12, 12), Size = new Size(260, 120), TabIndex = 0 };
        var general = new TabPage { Name = "general", Text = "General" };
        var advanced = new TabPage { Name = "advanced", Text = "Advanced" };
        var about = new TabPage { Name = "about", Text = "About" };
        general.Controls.Add(new TextBox { Name = "title", Location = new Point(8, 8), Size = new Size(150, 23) });
        advanced.Controls.Add(new CheckBox { Name = "verbose", Text = "Verbose", Location = new Point(8, 8), AutoSize = true });
        about.Controls.Add(new Label { Name = "version", Text = "Version 1.0", Location = new Point(8, 8), AutoSize = true });
        tabs.TabPages.AddRange([general, advanced, about]);
        Controls.Add(tabs);
        tabs.Selecting += (_, e) => TraceLog.Write("Selecting", tabs, TraceLog.Field("index", e.TabPageIndex));
        tabs.SelectedIndexChanged += (_, _) => TraceLog.Write("SelectedIndexChanged", tabs, TraceLog.Field("index", tabs.SelectedIndex));
        Finish(284, 144);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        for (int i = 0; i < tabs.TabCount; i++) yield return ("tabs.tab" + TraceLog.Number(i), ToClient(tabs, tabs.GetTabRect(i)));
    }
}
