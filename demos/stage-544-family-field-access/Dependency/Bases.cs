namespace FamilyFieldBases
{
    // Base classes in their own assembly: the fixture's derived classes reach these fields through
    // MemberRefs, as a SafeHandle subclass reaches SafeHandle.handle in CoreLib.
    public abstract class Counter
    {
        protected int count;
        protected internal int total;
        protected string name = "counter";
        public int Count => count;
        public abstract void Add(int value);
    }

    public class Holder<T>
    {
        protected T value;
        public T Value => value;
    }
}
