using System;

namespace ExceptionFilterFormulas
{
    public sealed class Holder
    {
        public int Value;
    }

    public sealed class RenderingException : Exception
    {
        public RenderingException(string message) : base(message) { }
    }

    // WinForms' ExceptionExtensions.IsCriticalException shape: a chain of type tests on its argument.
    public static class Critical
    {
        public static bool IsCriticalException(this Exception ex) =>
            ex is NullReferenceException || ex is OutOfMemoryException || ex is StackOverflowException ||
            ex is AccessViolationException || ex is RenderingException;

        // Nested branches instead of one disjunction.
        public static bool IsArgumentProblem(Exception ex)
        {
            if (ex is ArgumentNullException) return true;
            if (ex is ArgumentException) return !(ex is ArgumentOutOfRangeException);
            return false;
        }
    }

    // Stage 691 (#329 lane C3b): exception filters that are pure functions of the exception's type, with negation,
    // branches and calls to type-test predicates. WinForms' Control.WmPaint filters its paint handler with
    // `catch (Exception ex) when (!ex.IsCriticalException() || ex is ...)`.
    public static class Kernels
    {
        static int counter;

        static int Throw(int kind)
        {
            Holder holder = null;
            switch (kind)
            {
                case 0: throw new ArgumentException("argument");
                case 1: throw new NullReferenceException("thrown");
                case 2: return holder.Value; // a null dereference, raised by the runtime
                case 3: throw new ObjectDisposedException("disposed");
                case 4: throw new RenderingException("render");
                case 5: throw new ArgumentOutOfRangeException("range");
                case 6: throw new ArgumentNullException("null");
                default: return 7;
            }
        }

        static int Paint(int kind)
        {
            try
            {
                try { return Throw(kind); }
                catch (Exception ex) when (!ex.IsCriticalException() || ex is InvalidOperationException) { return 1; }
            }
            catch (Exception) { return 2; }
        }

        static int Arguments(int kind)
        {
            try
            {
                try { return Throw(kind); }
                catch (Exception ex) when (Critical.IsArgumentProblem(ex)) { return 1; }
            }
            catch (Exception) { return 2; }
        }

        public static int PaintFilterArgument() => Paint(0);
        public static int PaintFilterThrownNull() => Paint(1);
        public static int PaintFilterNullDereference() => Paint(2);
        public static int PaintFilterDisposed() => Paint(3);
        public static int PaintFilterUserCritical() => Paint(4);
        public static int PaintFilterNoThrow() => Paint(7);

        public static int BranchedArgument() => Arguments(0);
        public static int BranchedOutOfRange() => Arguments(5);
        public static int BranchedNull() => Arguments(6);
        public static int BranchedOther() => Arguments(3);

        static bool Noisy(Exception ex)
        {
            counter++;
            return ex != null;
        }

        // A filter with a side effect would run in the CLR's first pass, before inner finally blocks: still -2.
        public static int RejectSideEffectFilter()
        {
            try { throw new ArgumentException(); }
            catch (Exception ex) when (Noisy(ex)) { return counter; }
        }
    }
}
