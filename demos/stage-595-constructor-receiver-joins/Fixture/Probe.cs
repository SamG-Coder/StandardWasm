namespace ConstructorReceiverJoins
{
    // #401 sweep: WinForms' CsWin32 HandleRef<T>::.ctor sets a property after a conditional:
    // `Handle = obj is null ? default : obj.Handle`. The compiler pushes the constructor's `this`
    // (ldarg.0) before the branch and consumes it after the join, so it cannot bind it to a
    // straight-line consumer. That valid IL was reported as malformed (-1); it is unsupported (-2).
    public interface ISource { int Value { get; } }

    public sealed class Source : ISource { public int Value => 42; }

    // Control: a straight-line field assignment in a struct constructor.
    public struct Straight
    {
        public int Value;
        public Straight(int value) { Value = value; }
    }

    public struct AfterBranch
    {
        public AfterBranch(ISource source) { Value = source == null ? 0 : source.Value; }
        public int Value { get; set; }
    }

    public static class Probe
    {
        public static int StraightLine() => new Straight(41).Value + 1;

        public static int AfterJoin() => new AfterBranch(new Source()).Value + 1;
    }
}
