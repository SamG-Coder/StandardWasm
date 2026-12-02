namespace StandardWasm.ReferenceTraces;

/// <summary>TreeView: keyboard expand, collapse and selection; node click.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly TreeView tree;

    public FixtureForm() : base("Stage 400 TreeView")
    {
        SuspendLayout();
        tree = new TreeView { Name = "tree", Location = new Point(12, 12), Size = new Size(200, 150), HideSelection = false, TabIndex = 0 };
        var fruit = tree.Nodes.Add("fruit", "Fruit");
        fruit.Nodes.Add("apple", "Apple");
        fruit.Nodes.Add("pear", "Pear");
        var vegetables = tree.Nodes.Add("vegetables", "Vegetables");
        vegetables.Nodes.Add("leek", "Leek");
        vegetables.Nodes.Add("kale", "Kale").Nodes.Add("curly", "Curly kale");
        tree.Nodes.Add("grains", "Grains");
        Controls.Add(tree);
        tree.AfterSelect += (_, e) => TraceLog.Write("AfterSelect", tree, TraceLog.Field("node", e.Node!.FullPath) + "," + TraceLog.Field("action", (int)e.Action));
        tree.AfterExpand += (_, e) => TraceLog.Write("AfterExpand", tree, TraceLog.Field("node", e.Node!.FullPath));
        tree.AfterCollapse += (_, e) => TraceLog.Write("AfterCollapse", tree, TraceLog.Field("node", e.Node!.FullPath));
        Finish(224, 174);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        foreach (TreeNode node in tree.Nodes) yield return ("tree." + node.Name, ToClient(tree, node.Bounds));
    }
}
