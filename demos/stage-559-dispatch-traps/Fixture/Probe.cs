using System;

namespace DispatchTraps
{
    // Decision 0196 (Stage 559): a virtual call whose dispatch cannot be completed. Object.ToString
    // on a receiver that may be a Bird or an EventArgs: StandardWasm binds Bird's override, but an
    // EventArgs receiver (a compiler-owned host object) leaves the root Object dispatch unsupported.
    public class Animal
    {
        public virtual int Legs() => 4;
        public override string ToString() => "animal";
    }

    public sealed class Bird : Animal
    {
        public override int Legs() => 2;
        public override string ToString() => "bird";
    }

    public static class Probe
    {
        private static object Pick(int which) => which == 0 ? new Bird() : (object)EventArgs.Empty;

        // The trapped site: 0 dispatches to Bird.ToString; 1 reaches the unsupported receiver.
        public static int ReceiverToString(int which) => Pick(which).ToString().Length;

        // Supported virtual dispatch.
        public static int BirdLegs()
        {
            Animal animal = new Bird();
            return animal.Legs();
        }
    }
}
