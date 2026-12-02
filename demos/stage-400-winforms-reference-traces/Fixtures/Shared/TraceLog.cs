using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace StandardWasm.ReferenceTraces;

/// <summary>
/// Writes the fixture's observable behaviour as one JSON object per line on
/// standard output. The trace is part of the application itself, so the same
/// compiled bytes produce it on Windows and in the browser.
/// </summary>
/// <remarks>
/// The writer uses only <c>Console.Out.WriteLine(string)</c>, string
/// concatenation and integer formatting, which the console host contract
/// (decision 0039) already covers. It never uses JSON serializers or
/// reflection, so the trace does not widen the compiled closure.
/// Every line carries the sequence number, the event, its target control,
/// the form's client size and the innermost focused control at that moment.
/// </remarks>
internal static class TraceLog
{
    private static int sequence;

    /// <summary>The top-level fixture form whose client size and focus each line records.</summary>
    public static Form? Form;

    public static void Write(string name, Control? target, string? detail = null)
    {
        var line = new StringBuilder();
        line.Append("{\"seq\":").Append(Number(++sequence));
        line.Append(",\"event\":").Append(Quote(name));
        if (target != null) line.Append(",\"target\":").Append(Quote(NameOf(target)));
        if (Form != null)
        {
            Size client = Form.ClientSize;
            line.Append(",\"client\":[").Append(Number(client.Width)).Append(',').Append(Number(client.Height)).Append(']');
            Control? focused = Focused(Form);
            line.Append(",\"focus\":").Append(focused == null ? "null" : Quote(NameOf(focused)));
        }
        if (!string.IsNullOrEmpty(detail)) line.Append(',').Append(detail);
        line.Append('}');
        Console.Out.WriteLine(line.ToString());
        Console.Out.Flush();
    }

    /// <summary>The Main event records the platform. Comparisons ignore these fields.</summary>
    public static string Environment() =>
        Field("runtime", RuntimeInformation.FrameworkDescription) + "," + Field("os", RuntimeInformation.OSDescription);

    public static string NameOf(Control control) =>
        control is Form ? "form" : string.IsNullOrEmpty(control.Name) ? control.GetType().Name : control.Name;

    /// <summary>
    /// Follows ActiveControl through nested containers, as keyboard input
    /// would. A form without a focusable child reports no focus.
    /// </summary>
    public static Control? Focused(ContainerControl container)
    {
        Control? active = container.ActiveControl;
        while (active is ContainerControl nested && nested.ActiveControl != null) active = nested.ActiveControl;
        return active;
    }

    public static string Field(string name, string? value) => Quote(name) + ":" + (value == null ? "null" : Quote(value));

    public static string Field(string name, int value) => Quote(name) + ":" + Number(value);

    public static string Field(string name, bool value) => Quote(name) + ":" + (value ? "true" : "false");

    public static string Rectangle(string name, Rectangle bounds) =>
        Quote(name) + ":[" + Number(bounds.X) + "," + Number(bounds.Y) + "," + Number(bounds.Width) + "," + Number(bounds.Height) + "]";

    public static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Quote(string value)
    {
        var text = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c == '"' || c == '\\') text.Append('\\').Append(c);
            else if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        return text.Append('"').ToString();
    }
}
