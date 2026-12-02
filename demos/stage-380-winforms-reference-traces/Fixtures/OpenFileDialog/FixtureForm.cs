namespace StandardWasm.ReferenceTraces;

/// <summary>
/// OpenFileDialog: the common file dialog owned by the form, opened on the
/// application's own folder and cancelled. Only a selected file's name would be
/// traced, never the machine-specific path.
/// </summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 380 OpenFileDialog")
    {
        SuspendLayout();
        var open = new Button { Name = "open", Text = "Open…", Location = new Point(12, 12), Size = new Size(80, 27) };
        var chosen = new Label { Name = "chosen", Text = "No file", Location = new Point(104, 17), AutoSize = true };
        Controls.AddRange([open, chosen]);
        open.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Stage 380 open", Filter = "Assemblies (*.dll)|*.dll|All files (*.*)|*.*",
                InitialDirectory = AppContext.BaseDirectory, RestoreDirectory = true
            };
            dialog.FileOk += (_, _) => TraceLog.Write("FileOk", open, TraceLog.Field("file", Path.GetFileName(dialog.FileName)));
            TraceLog.Write("DialogShowing", open);
            DialogResult result = dialog.ShowDialog(this);
            TraceLog.Write("DialogResult", open, TraceLog.Field("result", (int)result) + "," +
                TraceLog.Field("file", Path.GetFileName(dialog.FileName)) + "," + TraceLog.Field("filterIndex", dialog.FilterIndex));
            if (result == DialogResult.OK) chosen.Text = Path.GetFileName(dialog.FileName);
        };
        chosen.TextChanged += (_, _) => TraceLog.Write("TextChanged", chosen, TraceLog.Field("text", chosen.Text));
        Finish(300, 52);
    }
}
