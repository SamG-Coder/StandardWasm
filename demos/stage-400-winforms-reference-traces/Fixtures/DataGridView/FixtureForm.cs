namespace StandardWasm.ReferenceTraces;

/// <summary>DataGridView: cell selection by click and arrows, editing by keystroke, commit with Enter.</summary>
internal sealed class FixtureForm : TracedForm
{
    private readonly DataGridView grid;

    public FixtureForm() : base("Stage 400 DataGridView")
    {
        SuspendLayout();
        grid = new DataGridView
        {
            Name = "grid", Location = new Point(12, 12), Size = new Size(300, 120), AllowUserToAddRows = false,
            RowHeadersWidth = 30, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, TabIndex = 0
        };
        grid.Columns.Add("item", "Item");
        grid.Columns.Add("quantity", "Qty");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "done", HeaderText = "Done", Width = 50 });
        grid.Rows.Add("Bread", "2", false);
        grid.Rows.Add("Milk", "1", true);
        grid.Rows.Add("Eggs", "12", false);
        Controls.Add(grid);
        string Cell(int column, int row) => "\"cell\":[" + TraceLog.Number(column) + "," + TraceLog.Number(row) + "]";
        grid.CurrentCellChanged += (_, _) => TraceLog.Write("CurrentCellChanged", grid,
            grid.CurrentCell == null ? "\"cell\":null" : Cell(grid.CurrentCell.ColumnIndex, grid.CurrentCell.RowIndex));
        grid.CellBeginEdit += (_, e) => TraceLog.Write("CellBeginEdit", grid, Cell(e.ColumnIndex, e.RowIndex));
        grid.CellEndEdit += (_, e) => TraceLog.Write("CellEndEdit", grid, Cell(e.ColumnIndex, e.RowIndex));
        grid.CellValueChanged += (_, e) => TraceLog.Write("CellValueChanged", grid,
            Cell(e.ColumnIndex, e.RowIndex) + "," + TraceLog.Field("value", Convert.ToString(grid[e.ColumnIndex, e.RowIndex].Value)));
        Finish(324, 144);
    }

    protected override IEnumerable<(string Name, Rectangle Bounds)> Parts()
    {
        for (int row = 0; row < grid.Rows.Count; row++)
            for (int column = 0; column < grid.Columns.Count; column++)
                yield return ("grid." + TraceLog.Number(column) + "." + TraceLog.Number(row),
                    ToClient(grid, grid.GetCellDisplayRectangle(column, row, false)));
    }
}
