using System;

namespace EventArgsSubclassEvents
{
    // Two EventArgs subclasses in the shape of WinForms' MouseEventArgs and PaintEventArgs: ordinary classes
    // deriving from System.EventArgs, each with its own fields.
    public class MouseArgs : EventArgs
    {
        public readonly int X, Y;
        public MouseArgs(int x, int y) { X = x; Y = y; }
    }

    public sealed class PaintArgs : EventArgs
    {
        public readonly int Clip;
        public PaintArgs(int clip) { Clip = clip; }
    }

    // A MouseArgs subclass, as HandledMouseEventArgs derives from MouseEventArgs.
    public sealed class HandledMouseArgs : MouseArgs
    {
        public bool Handled;
        public HandledMouseArgs(int x, int y) : base(x, y) { }
    }

    // Records what each handler saw. Handlers see the static type EventArgs and downcast.
    public sealed class Recorder
    {
        public int Total;

        // `e is MouseArgs m`: isinst on an EventArgs-typed value.
        public void OnAny(object sender, EventArgs e)
        {
            if (e is MouseArgs mouse) Total = Total * 10 + mouse.X + mouse.Y;
            else if (e is PaintArgs paint) Total = Total * 10 + paint.Clip;
            else Total = Total * 10 + 9;
        }

        // `(PaintArgs)e`: castclass on an EventArgs-typed value, which throws for any other instance.
        public void OnPaint(object sender, EventArgs e) => Total = Total * 100 + ((PaintArgs)e).Clip * 3;

        // A handler that writes through the downcast instance.
        public void OnHandled(object sender, EventArgs e)
        {
            if (e is HandledMouseArgs handled) handled.Handled = true;
        }
    }

    // The shape of a WinForms control: an EventHandler event raised with any EventArgs, and a protected virtual
    // On* method taking EventArgs that a derived control overrides and downcasts in.
    public class Control
    {
        public event EventHandler Changed;
        public EventArgs Last;
        public int Seen;

        public void Raise(EventArgs e)
        {
            Last = e;
            Changed?.Invoke(this, e);
            OnChanged(e);
        }

        protected virtual void OnChanged(EventArgs e) => Seen += 1;
    }

    public sealed class Panel : Control
    {
        protected override void OnChanged(EventArgs e)
        {
            if (e is PaintArgs paint) Seen += paint.Clip * 100;
            base.OnChanged(e);
        }
    }

    // Compiled strictly: every kernel builds and must return the x86 CLR's value.
    public static class Kernels
    {
        // One multicast EventHandler raised with each subclass and with EventArgs.Empty.
        public static int RaiseEachSubclass()
        {
            var control = new Control();
            var recorder = new Recorder();
            control.Changed += recorder.OnAny;
            control.Raise(new MouseArgs(3, 4));
            control.Raise(new PaintArgs(5));
            control.Raise(EventArgs.Empty);
            return recorder.Total * 10 + control.Seen;
        }

        // Two handlers on one event: both see the same instance.
        public static int TwoHandlers()
        {
            var control = new Control();
            var recorder = new Recorder();
            control.Changed += recorder.OnAny;
            control.Changed += recorder.OnPaint;
            control.Raise(new PaintArgs(2));
            return recorder.Total;
        }

        // A failed downcast in a handler throws InvalidCastException, as on the CLR.
        public static int WrongDowncast()
        {
            var control = new Control();
            var recorder = new Recorder();
            control.Changed += recorder.OnPaint;
            try { control.Raise(new MouseArgs(1, 1)); return recorder.Total; }
            catch (InvalidCastException) { return -5; }
        }

        // A handler's write through the downcast reaches the raiser's instance.
        public static int HandlerWritesBack()
        {
            var control = new Control();
            var recorder = new Recorder();
            control.Changed += recorder.OnHandled;
            var args = new HandledMouseArgs(1, 2);
            control.Raise(args);
            return (args.Handled ? 100 : 0) + (ReferenceEquals(control.Last, args) ? 10 : 0) + args.X + args.Y;
        }

        // A protected virtual On*(EventArgs) override downcasts the subclass it was given.
        public static int VirtualOverrideDowncasts()
        {
            var panel = new Panel();
            panel.Raise(new PaintArgs(7));
            panel.Raise(new MouseArgs(1, 1));
            return panel.Seen;
        }

        // An EventArgs-typed field keeps the subclass instance and its fields.
        public static int FieldKeepsSubclass()
        {
            var control = new Control();
            control.Raise(new MouseArgs(20, 22));
            var mouse = control.Last as MouseArgs;
            return (mouse == null ? 0 : mouse.X + mouse.Y) + (control.Last is PaintArgs ? 1000 : 0);
        }

        // castclass/isinst EventArgs on an object (#232: Control.InvokeMarshaledCallbackDo casts `_args[1]`).
        public static int CastToEventArgs()
        {
            object subclass = new MouseArgs(2, 3), empty = EventArgs.Empty, text = "no", none = null;
            int result = ((MouseArgs)(EventArgs)subclass).X * 1000 + (ReferenceEquals((EventArgs)empty, EventArgs.Empty) ? 100 : 0);
            result += (subclass is EventArgs ? 10 : 0) + (text is EventArgs ? 5 : 0) + (none is EventArgs ? 3 : 0) +
                ((EventArgs)none == null ? 1 : 0);
            return result;
        }

        public static int CastToEventArgsFails()
        {
            object text = "no";
            try { return ((EventArgs)text) == null ? 1 : 2; }
            catch (InvalidCastException) { return -9; }
        }

        // The shape of InvokeMarshaledCallbackDo: an EventHandler raised with arguments taken back out of an object[].
        public static int MarshaledArguments()
        {
            var control = new Control();
            var recorder = new Recorder();
            EventHandler handler = recorder.OnAny;
            object[] args = { control, new PaintArgs(6) };
            handler(args[0], (EventArgs)args[1]);
            args[1] = EventArgs.Empty;
            handler(args[0], (EventArgs)args[1]);
            return recorder.Total;
        }
    }
}
