namespace NestedFamilyBases
{
    // System.ComponentModel.Component's shape: protected members declared in their own assembly.
    public class Component
    {
        private readonly bool _design;
        public Component(bool design) { _design = design; }
        protected bool DesignMode => _design;
        protected int Weight(int scale) => scale + 1;
        protected virtual int Rank() => 3;
    }
}
