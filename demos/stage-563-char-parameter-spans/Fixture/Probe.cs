using System;

namespace CharParameterSpans;

// Swarm G1 (#329): `new ReadOnlySpan<char>(ref parameter)` over a char parameter, as
// String.Split(char separator, ...) builds its one-separator span (ldarga.s 1; newobj). That site
// stopped 10 reached WinForms methods. Char locals already had this view; parameters did not.
public static class Probe
{
    private static int Sum(ReadOnlySpan<char> values)
    {
        int sum = values.Length * 1000;
        for (int i = 0; i < values.Length; i++) sum += values[i];
        return sum;
    }

    private static int One(char separator) => Sum(new ReadOnlySpan<char>(in separator));

    public static int SingleFromParameter() => One(',');

    // The view and the parameter are one location: a later write to the parameter is visible.
    private static int Alias(char value)
    {
        var view = new ReadOnlySpan<char>(in value);
        int before = view[0];
        value = (char)(value + 2);
        return before * 1000 + view[0];
    }

    public static int ParameterWriteVisible() => Alias('a');

    private static int Separators(string text, char separator)
    {
        ReadOnlySpan<char> one = new ReadOnlySpan<char>(in separator);
        int count = 0;
        for (int i = 0; i < text.Length; i++)
            if (text[i] == one[0]) count++;
        return count * 100 + one.Length;
    }

    public static int CountSeparators() => Separators("a;b;;c;d", ';');
}
