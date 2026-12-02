namespace StandardWasm.ReferenceTraces;

/// <summary>MessageBox: an owned modal message box answered with the keyboard, twice.</summary>
internal sealed class FixtureForm : TracedForm
{
    public FixtureForm() : base("Stage 400 MessageBox")
    {
        SuspendLayout();
        var ask = new Button { Name = "ask", Text = "Ask", Location = new Point(12, 12), Size = new Size(80, 27) };
        var answer = new Label { Name = "answer", Text = "No answer", Location = new Point(104, 17), AutoSize = true };
        Controls.AddRange([ask, answer]);
        ask.Click += (_, _) =>
        {
            TraceLog.Write("MessageBoxShowing", ask);
            DialogResult result = MessageBox.Show(this, "Save changes to the document?", "Stage 400", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            TraceLog.Write("MessageBoxResult", ask, TraceLog.Field("result", (int)result));
            answer.Text = "Answer " + TraceLog.Number((int)result);
        };
        answer.TextChanged += (_, _) => TraceLog.Write("TextChanged", answer, TraceLog.Field("text", answer.Text));
        Finish(260, 52);
    }
}
