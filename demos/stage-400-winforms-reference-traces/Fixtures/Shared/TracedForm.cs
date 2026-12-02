namespace StandardWasm.ReferenceTraces;

/// <summary>
/// Base form for every fixture. It records the form lifecycle, publishes the
/// child layout once the form is shown, and then reaches a known idle point:
/// Shown → BeginInvoke → one Timer tick. External drivers wait for the Timer
/// line before they send any input, so startup ordering never races input.
/// </summary>
internal class TracedForm : Form
{
    private readonly System.Windows.Forms.Timer settle = new() { Interval = 50 };

    protected TracedForm(string title)
    {
        TraceLog.Form = this;
        Text = title;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(40, 40);
        HandleCreated += (_, _) => TraceLog.Write("HandleCreated", this);
        Load += (_, _) => TraceLog.Write("Load", this,
            TraceLog.Field("dpi", DeviceDpi) + "," + TraceLog.Field("font", Font.Name) + "," +
            TraceLog.Field("fontPoints", (int)Math.Round(Font.SizeInPoints * 100)) + "," +
            TraceLog.Rectangle("bounds", new Rectangle(Point.Empty, Size)));
        Shown += (_, _) =>
        {
            TraceLog.Write("Shown", this);
            TraceLog.Write("Layout", this, LayoutDetail());
            // BeginInvoke posts to this thread's queue; it runs after Shown returns.
            BeginInvoke(() =>
            {
                TraceLog.Write("BeginInvoke", this);
                settle.Start();
            });
        };
        settle.Tick += (_, _) =>
        {
            // One tick only: a second tick would interleave nondeterministically with input.
            settle.Stop();
            TraceLog.Write("Timer", this);
        };
        // Paint lines record that the form painted. Their count and clip depend on
        // invalidation timing, so the comparison checks presence, not order.
        Paint += (_, e) => TraceLog.Write("Paint", this, TraceLog.Rectangle("clip", e.ClipRectangle));
        Resize += (_, _) => TraceLog.Write("Resize", this);
        FormClosing += (_, e) => TraceLog.Write("FormClosing", this, TraceLog.Field("reason", (int)e.CloseReason));
        FormClosed += (_, e) => TraceLog.Write("FormClosed", this, TraceLog.Field("reason", (int)e.CloseReason));
    }

    /// <summary>
    /// Ends the fixture's designer-style initialization: the layout was authored
    /// at 96 DPI and scales with the device DPI, as a designer form with
    /// AutoScaleMode.Dpi does. Then hooks the input and focus events every
    /// fixture records, for each control in the form.
    /// </summary>
    protected void Finish(int clientWidth, int clientHeight)
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(clientWidth, clientHeight);
        foreach (Control control in Descendants(this)) Watch(control);
        ResumeLayout(false);
        PerformLayout();
    }

    private static void Watch(Control control)
    {
        control.Enter += (_, _) => TraceLog.Write("Enter", control);
        control.Leave += (_, _) => TraceLog.Write("Leave", control);
        control.Click += (_, _) => TraceLog.Write("Click", control);
        control.MouseDown += (_, e) => TraceLog.Write("MouseDown", control, Mouse(e));
        control.MouseUp += (_, e) => TraceLog.Write("MouseUp", control, Mouse(e));
        control.KeyDown += (_, e) => TraceLog.Write("KeyDown", control, TraceLog.Field("key", (int)e.KeyCode));
        control.KeyPress += (_, e) => TraceLog.Write("KeyPress", control, TraceLog.Field("char", e.KeyChar.ToString()));
        control.KeyUp += (_, e) => TraceLog.Write("KeyUp", control, TraceLog.Field("key", (int)e.KeyCode));
    }

    private static string Mouse(MouseEventArgs e) =>
        TraceLog.Field("button", (int)e.Button) + "," + TraceLog.Field("x", e.X) + "," + TraceLog.Field("y", e.Y);

    /// <summary>Bounds of every named descendant in form client coordinates, plus fixture parts.</summary>
    private string LayoutDetail()
    {
        var items = new List<string>();
        foreach (Control control in Descendants(this))
        {
            // The control's window rectangle, borders included, in form client coordinates.
            Rectangle bounds = RectangleToClient(control.Parent!.RectangleToScreen(control.Bounds));
            items.Add("{" + TraceLog.Field("name", TraceLog.NameOf(control)) + "," +
                TraceLog.Rectangle("bounds", bounds) + "," +
                TraceLog.Field("text", control.Text) + "}");
        }
        foreach (var (name, bounds) in Parts())
            items.Add("{" + TraceLog.Field("name", name) + "," + TraceLog.Rectangle("bounds", bounds) + "}");
        return "\"controls\":[" + string.Join(",", items) + "]";
    }

    /// <summary>
    /// Named regions inside controls (tab headers, list items) in form client
    /// coordinates, so drivers can address them without knowing the theme.
    /// </summary>
    protected virtual IEnumerable<(string Name, Rectangle Bounds)> Parts() => [];

    protected Rectangle ToClient(Control owner, Rectangle bounds) =>
        new(PointToClient(owner.PointToScreen(bounds.Location)), bounds.Size);

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }
}
