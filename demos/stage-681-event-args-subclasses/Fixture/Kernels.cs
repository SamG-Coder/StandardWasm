using System;

namespace EventArgsSubclassesFixture
{
    // A FormClosedEventArgs-like class: an ordinary class deriving from System.EventArgs.
    public sealed class ClosedArgs : EventArgs
    {
        public readonly int Reason;
        public ClosedArgs(int reason) { Reason = reason; }
    }

    public class Window
    {
        public int Log;
        protected virtual void OnClosed(EventArgs e) { Log += 1; }
        protected virtual void OnFormClosed(EventArgs e) { Log += 10; }
    }

    // The shape of WinForms' Form.WmClose (System.Windows.Forms MethodDef 18069): a form calls the
    // protected virtual OnClosed / OnFormClosed on other instances of its own class (its MDI children).
    public class Form : Window
    {
        public Form[] Children = new Form[0];
        public bool Open = true;
        protected override void OnClosed(EventArgs e) { Log += 100; base.OnClosed(e); }

        public int CloseWith(EventArgs e)
        {
            foreach (Form child in Children)
            {
                if (!child.Open) continue;
                child.OnClosed(e);
                child.OnFormClosed(e);
            }
            OnClosed(e);
            int total = Log;
            foreach (Form child in Children) total = unchecked(total * 1000 + child.Log);
            return total;
        }

        public int ClosedBy(ClosedArgs e) => CloseWith(EventArgs.Empty) + e.Reason;
    }

    public sealed class Dialog : Form
    {
        protected override void OnFormClosed(EventArgs e) { Log += 5000; }
    }

    public class MainForm : Form
    {
        protected override void OnFormClosed(EventArgs e) { Log += 7; base.OnFormClosed(e); }
        protected override void OnClosed(EventArgs e) { Log += 3; base.OnClosed(e); }
    }

    public static class Kernels
    {
        private static int fired;
        private static void OnFired(object sender, EventArgs e) { fired++; }

        // Protected virtuals called on sibling instances dispatch to each child's own override.
        public static int ChildrenClose()
        {
            var form = new MainForm { Children = new Form[] { new MainForm(), new Dialog(), new Form { Open = false } } };
            return form.CloseWith(EventArgs.Empty);
        }

        public static int NestedChildrenClose()
        {
            var inner = new Form { Children = new Form[] { new Dialog() } };
            var outer = new Form { Children = new Form[] { inner, new MainForm() } };
            return outer.CloseWith(EventArgs.Empty) + inner.Log;
        }

        // A subclass passed where the subclass itself is expected is an ordinary class argument.
        public static int SubclassParameter() => new Form { Children = new Form[] { new Dialog() } }.ClosedBy(new ClosedArgs(4));

        // An EventArgs subclass where EventArgs is expected: valid IL. It was diagnosed -2 at the call until
        // decision 0217 made EventArgs values eqref, so the instance now passes unchanged.
        public static int SubclassArgument() => new Form { Children = new Form[] { new Dialog() } }.CloseWith(new ClosedArgs(3));

        // The same through an EventHandler invocation (Stage 685 covers handlers that downcast).
        public static int SubclassHandler()
        {
            EventHandler handler = OnFired;
            handler(null, new ClosedArgs(1));
            return fired;
        }
    }
}
