namespace ValueConstructorTailCalls
{
    public class Control
    {
        public int LayoutSuspendCount;
        public void SuspendLayout() => LayoutSuspendCount++;
        public void ResumeLayout(bool performLayout) => LayoutSuspendCount -= performLayout ? 1 : 10;
    }

    // WinForms' SuspendLayoutScope: the constructor stores its fields and then ends in a void call.
    public readonly ref struct SuspendLayoutScope
    {
        private readonly Control _control;
        private readonly bool _performLayout;

        public SuspendLayoutScope(Control control, bool performLayout = true)
        {
            _control = control;
            _performLayout = performLayout;
            _control?.SuspendLayout();
        }

        public int Depth => _control == null ? -1 : _control.LayoutSuspendCount * 10 + (_performLayout ? 1 : 0);
        public void Dispose() => _control?.ResumeLayout(_performLayout);
    }

    // The same shape on an ordinary struct, ending in a non-null call.
    public struct Counter
    {
        public int Value;
        public Counter(Control control) { Value = 5; control.SuspendLayout(); }
    }

    public static class Kernels
    {
        public static int ScopeOnControl()
        {
            var control = new Control();
            int depth;
            using (var scope = new SuspendLayoutScope(control)) depth = scope.Depth;
            return depth * 100 + control.LayoutSuspendCount;
        }

        public static int ScopeOnNull() => new SuspendLayoutScope(null, false).Depth;

        public static int NestedScopes()
        {
            var control = new Control();
            var outer = new SuspendLayoutScope(control, false);
            var inner = new SuspendLayoutScope(control);
            return outer.Depth * 1000 + inner.Depth;
        }

        public static int PlainStruct()
        {
            var control = new Control();
            var counter = new Counter(control);
            return counter.Value * 10 + control.LayoutSuspendCount;
        }
    }
}
