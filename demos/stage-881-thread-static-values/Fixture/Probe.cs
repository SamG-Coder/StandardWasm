using System;

namespace ThreadStaticFields;

// Stage 881 (decision 0236): thread statics are ordinary statics on one thread; an addressed mutable static struct that holds
// a managed reference uses a GC value cell (WinForms' ControlPaint.GetFocusPen addresses a [ThreadStatic] Color).

public struct Tint
{
    public int Argb;
    public Tint(int argb) { Argb = argb; }
    public int Brightness() => (Argb & 0xff) + (Argb >> 8 & 0xff);
    public void Bump() => Argb += 0x10101;
}

public struct Labelled
{
    public string Name;
    public int Count;
    public void Bump() { Count++; Name += "!"; }
}

public static class Probe
{
    [ThreadStatic] static Labelled t_label;
    static Labelled s_label = new Labelled { Name = "start", Count = 3 };

    public static int ThreadStaticManagedMutate()
    {
        t_label = new Labelled { Name = "pen", Count = 1 };
        t_label.Bump();
        t_label.Bump();
        Labelled copy = t_label;
        copy.Bump();
        return t_label.Count * 100 + t_label.Name.Length * 10 + copy.Count;
    }

    public static int InitializedManagedMutate()
    {
        s_label.Bump();
        ref Labelled alias = ref s_label;
        alias.Count += 40;
        return s_label.Count * 100 + s_label.Name.Length;
    }

    [ThreadStatic] static Tint t_tint;
    [ThreadStatic] static int t_count;
    [ThreadStatic] static string t_name;
    static Tint s_tint;

    public static int ThreadStaticStructCall()
    {
        t_tint = new Tint(0x112233);
        return t_tint.Brightness();
    }

    public static int ThreadStaticStructMutate()
    {
        t_tint = new Tint(0x010203);
        t_tint.Bump();
        t_tint.Bump();
        return t_tint.Argb;
    }

    public static int ThreadStaticScalarByref()
    {
        t_count = 5;
        System.Threading.Interlocked.Increment(ref t_count);
        Add(ref t_count, 10);
        return t_count;
    }

    public static int ThreadStaticReference() { t_name ??= "focus"; return t_name.Length; }

    public static int OrdinaryStructCall()
    {
        s_tint = new Tint(0x445566);
        s_tint.Bump();
        return s_tint.Brightness();
    }

    [ThreadStatic] static System.Drawing.Color t_focusColor;

    public static int ThreadStaticColor()
    {
        t_focusColor = System.Drawing.Color.FromArgb(255, 10, 200, 30);
        return (int)(t_focusColor.GetBrightness() * 1000) * 100 + (t_focusColor.ToArgb() == System.Drawing.Color.FromArgb(255, 10, 200, 30).ToArgb() ? 1 : 0);
    }

    static System.Drawing.Color s_color;

    public static int OrdinaryColor()
    {
        s_color = System.Drawing.Color.FromArgb(255, 10, 200, 30);
        return (int)(s_color.GetBrightness() * 1000);
    }

    // Both Color cases in one trapping build (verify.mjs): strict builds stop past the ldsflda, in String.Join.
    public static int Colors() => ThreadStaticColor() * 1000 + OrdinaryColor();

    static void Add(ref int target, int value) => target += value;
}
