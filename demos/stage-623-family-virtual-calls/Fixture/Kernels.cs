using FamilyVirtualBases;

namespace FamilyVirtualCalls
{
    // WinForms' Control.GetService<T>(): callvirt Component::GetService on this, from a derived class in another assembly.
    public class Control : ServiceHost
    {
        internal T Service<T>() => (T)GetService(typeof(T));
        internal object Plain() => GetService(typeof(int));
        internal int Scaled(int scale) => Weight(scale) * 2;
    }

    // An override in the fixture: the same callvirt must dispatch to it.
    public sealed class Button : Control
    {
        protected override int Weight(int scale) => scale * 10;
    }

    public static class Kernels
    {
        public static int PlainCall() => (int)new Control().Plain();
        public static int GenericCall() => new Control().Service<int>();
        public static int MissingService() => new Control().Service<string>() == null ? 3 : -3;
        public static int BaseBody() => new Control().Scaled(4);
        public static int OverrideBody() => new Button().Scaled(4);
        private static int MixedReceivers(int pick) => (pick == 0 ? new Control() : new Button()).Scaled(5);
        public static int BothReceivers() => MixedReceivers(0) * 1000 + MixedReceivers(1);
    }
}
