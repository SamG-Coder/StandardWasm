using NestedFamilyBases;

namespace NestedFamilyAccess
{
    // WinForms' Form and its nested ControlCollection: the nested class reads protected members of Form's base
    // (declared in another assembly) through its _owner field, a receiver of the enclosing class.
    public class Form : Component
    {
        public Form(bool design) : base(design) { }

        public sealed class ControlCollection
        {
            private readonly Form _owner;
            public ControlCollection(Form owner) { _owner = owner; }
            internal int Add() => _owner.DesignMode ? 1 : 2;
            internal int Weighted(int scale) => _owner.Weight(scale);
            internal int Ranked() => _owner.Rank();

            // Two levels deep: the outermost class supplies the access.
            public sealed class Entry
            {
                private readonly Form _form;
                public Entry(Form form) { _form = form; }
                internal int Read() => _form.DesignMode ? 10 : 20;
            }
        }
    }

    // An override in the fixture: the nested class's callvirt must dispatch to it.
    public sealed class DialogForm : Form
    {
        public DialogForm() : base(true) { }
        protected override int Rank() => 30;
    }

    public static class Kernels
    {
        public static int DesignModeOff() => new Form.ControlCollection(new Form(false)).Add();
        public static int DesignModeOn() => new Form.ControlCollection(new Form(true)).Add();
        public static int DerivedReceiver() => new Form.ControlCollection(new DialogForm()).Add();
        public static int NonVirtualMethod() => new Form.ControlCollection(new Form(false)).Weighted(6);
        public static int VirtualBase() => new Form.ControlCollection(new Form(false)).Ranked();
        public static int VirtualOverride() => new Form.ControlCollection(new DialogForm()).Ranked();
        public static int DoublyNested() => new Form.ControlCollection.Entry(new Form(true)).Read();
    }
}
