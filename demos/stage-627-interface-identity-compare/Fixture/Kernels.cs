namespace InterfaceIdentityCompare
{
    // WinForms' shape: Control does not implement IButtonControl, but its Button subclass does.
    public interface IButtonControl { int Result { get; } }

    public class Control { public int Tag; }

    public sealed class Button : Control, IButtonControl { public int Result => 7; }

    public sealed class Form
    {
        public IButtonControl AcceptButton;

        // Form.AfterControlRemoved: `if (value == AcceptButton) AcceptButton = null;` (bne.un.s on the two references).
        internal int Remove(Control value)
        {
            if (value == AcceptButton)
            {
                AcceptButton = null;
                return 1;
            }
            return 2;
        }

        // The same comparison as a value (ceq), and its negation.
        internal bool IsAccept(Control value) => value == AcceptButton;
        internal bool IsOther(Control value) => value != AcceptButton;
    }

    public static class Kernels
    {
        public static int SameObject()
        {
            var button = new Button();
            var form = new Form { AcceptButton = button };
            return form.Remove(button) * 10 + (form.AcceptButton == null ? 1 : 0);
        }

        public static int DifferentObject()
        {
            var form = new Form { AcceptButton = new Button() };
            return form.Remove(new Button()) * 10 + (form.AcceptButton == null ? 1 : 0);
        }

        public static int PlainControl() => new Form { AcceptButton = new Button() }.Remove(new Control());
        public static int BothNull() => new Form().Remove(null);
        public static int NullControl() => new Form { AcceptButton = new Button() }.Remove(null);

        public static int ComparisonValues()
        {
            var button = new Button();
            var form = new Form { AcceptButton = button };
            return (form.IsAccept(button) ? 1 : 0) + (form.IsAccept(new Control()) ? 10 : 0) +
                (form.IsOther(button) ? 100 : 0) + (form.IsOther(new Button()) ? 1000 : 0);
        }
    }
}
