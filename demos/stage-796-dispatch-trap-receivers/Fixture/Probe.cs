namespace DispatchTrapReceivers
{
    public class Animal
    {
        public virtual Animal Clone() => new Animal();
        public virtual int Legs() => 4;
    }

    // A covariant return override (C# 9): Bird.Clone returns Bird where Animal.Clone returns Animal. Its case at an
    // Animal.Clone site does not bind yet, so a trapping build traps that receiver and names it.
    public sealed class Bird : Animal
    {
        public override Bird Clone() => new Bird();
        public override int Legs() => 2;
    }

    public static class Probe
    {
        private static Animal Pick(int which) => which == 0 ? new Animal() : new Bird();

        public static int CloneLegs(int which) => Pick(which).Clone().Legs();
    }
}
