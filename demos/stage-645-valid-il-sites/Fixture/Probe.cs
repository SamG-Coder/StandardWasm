using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace ValidIlSites;

// Form.AfterControlRemoved's shape: a class reference compared with an interface reference.
public interface IButtonControl { int Id { get; } }

public class Control { public int Tag; }

public sealed class Button : Control, IButtonControl { public int Id => Tag; }

public class Form : Control
{
    private Control _client;
    public IButtonControl AcceptButton { get; set; }
    public IButtonControl CancelButton { get; set; }
    public Control Client { get => _client; set => _client = value; }

    // Same IL as System.Windows.Forms.Form.AfterControlRemoved: `bne.un.s` between a Control and an
    // IButtonControl returned by a property, then between a Control and a Control field.
    public int AfterControlRemoved(Control control)
    {
        int cleared = 0;
        if (control == AcceptButton) { AcceptButton = null; cleared |= 1; }
        if (control == CancelButton) { CancelButton = null; cleared |= 2; }
        if (control == _client) { _client = null; cleared |= 4; }
        return cleared;
    }
}

// VARIANT's access pattern (CsWin32): an [UnscopedRef] property returns a ref into the value, and the
// payload is an explicit union read through the returned ref. (VARIANT itself nests that union in
// a sequential struct inside a second explicit union; nested explicit views are not laid out yet.)
public struct Variant
{
    public ushort vt_;
    public ushort wReserved1, wReserved2, wReserved3;
    public Data data_;

    [StructLayout(LayoutKind.Explicit)]
    public struct Data
    {
        [FieldOffset(0)] public long llVal;
        [FieldOffset(0)] public int intVal;
        [FieldOffset(0)] public short iVal;
        [FieldOffset(0)] public double dblVal;

        public Data(long bits) { intVal = 0; iVal = 0; dblVal = 0; llVal = bits; }
    }

    public Variant(ushort vt, long bits)
    {
        vt_ = vt;
        wReserved1 = wReserved2 = wReserved3 = 0;
        data_ = new Data(bits);
    }

    [UnscopedRef] public ref Data data => ref data_;
}

public class Ambient { public object Value; public int Released; }

public static class Probe
{
    // Control.ActiveXImpl.get_AmbientBackColor's shape: `ldloca; call get_data; ldfld intVal` on a
    // VARIANT local inside a try/finally. (Its `get_vt`, a ref to a scalar field of the receiver, is a
    // separate located -2 in get_vt's own body, so the type tag is passed here.)
    static int AmbientValue(Ambient ambient, ushort vt, long bits)
    {
        Variant property = new Variant(vt, bits);
        try
        {
            if (vt == 3 || vt == 22)
                ambient.Value = property.data.intVal * 2 + 1;
        }
        finally
        {
            ambient.Released++;
        }
        return ambient.Value is int value ? value + 100 * ambient.Released : -7;
    }

    public static int InterfaceIdentity()
    {
        var accept = new Button { Tag = 3 };
        var cancel = new Button { Tag = 5 };
        var client = new Control { Tag = 7 };
        var form = new Form { AcceptButton = accept, CancelButton = cancel, Client = client };
        int result = form.AfterControlRemoved(client);                   // 4
        result = result * 10 + form.AfterControlRemoved(new Control());  // 0
        result = result * 10 + form.AfterControlRemoved(cancel);         // 2
        result = result * 10 + form.AfterControlRemoved(accept);         // 1
        result = result * 10 + form.AfterControlRemoved(accept);         // 0
        return result * 10 + (form.AcceptButton == null && form.Client == null ? 1 : 0);
    }

    public static int UnionFieldThroughRef()
    {
        int sum = AmbientValue(new Ambient(), 3, 0x1234_5678_0000_0015);  // intVal 21 -> 43 + 100
        sum = sum * 1000 + AmbientValue(new Ambient(), 22, -2L);          // intVal -2 -> -3 + 100
        sum = sum * 1000 + AmbientValue(new Ambient(), 8, 99);            // other vt -> -7
        var variant = new Variant(3, 0x0000_0009_0001_0003);
        // The overlapping views of one slot, each read through the returned ref.
        return sum * 7 + (int)(variant.data.llVal >> 32) * 1000 + variant.data.intVal * 10 + variant.data.iVal;
    }

    // A store into an explicit union through the ref that get_data returns rewrites the overlapping slot
    // in the location's snapshot (decision 0238; this was a located -2 at the stfld before Stage 862).
    public static int UnionStoreThroughRef()
    {
        var variant = new Variant(3, 0x0000_0001_0000_0010);
        variant.data.intVal = 40;
        return (int)(variant.data.llVal >> 32) + variant.data.intVal;
    }
}
