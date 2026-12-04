using System;
using System.IO;
using System.Runtime.InteropServices;

namespace FilterPredicates
{
    // System.Drawing's SystemFonts.DefaultFont and GetFontFromData catch font failures with
    // `catch (Exception ex) when (!IsCriticalFontException(ex))`, where the predicate is a type-test disjunction.
    public static class Filters
    {
        // The same six types as SystemFonts.IsCriticalFontException, negated as there.
        private static bool IsCritical(Exception ex) => !(ex is ExternalException || ex is ArgumentException ||
            ex is OutOfMemoryException || ex is InvalidOperationException || ex is NotImplementedException ||
            ex is FileNotFoundException);

        // The plain form: true for the types the filter accepts.
        private static bool IsRecoverable(Exception ex) => ex is FormatException || ex is OverflowException;

        private static void Fail(int kind)
        {
            switch (kind)
            {
                case 1: throw new ArgumentException("font");
                case 2: throw new InvalidOperationException();
                case 3: throw new FileNotFoundException();
                case 4: throw new NullReferenceException();
                case 5: throw new FormatException();
                case 6: throw new OverflowException();
                case 7: throw new DivideByZeroException();
            }
        }

        public static int Negated(int kind)
        {
            int result = 10;
            try
            {
                try
                {
                    Fail(kind);
                    result = 1;
                }
                catch (Exception ex) when (!IsCritical(ex))
                {
                    result = 2;
                }
            }
            catch (Exception)
            {
                result = 3; // an exception the filter rejected
            }
            return result;
        }

        public static int Plain(int kind)
        {
            int result = 10;
            try
            {
                try
                {
                    Fail(kind);
                    result = 1;
                }
                catch (Exception ex) when (IsRecoverable(ex))
                {
                    result = 2;
                }
            }
            catch (Exception)
            {
                result = 3;
            }
            return result;
        }

        public static int Inline(int kind)
        {
            int result = 10;
            try
            {
                try
                {
                    Fail(kind);
                    result = 1;
                }
                catch (Exception ex) when (ex is ExternalException || ex is ArgumentException || ex is OutOfMemoryException ||
                    ex is InvalidOperationException || ex is NotImplementedException || ex is FileNotFoundException)
                {
                    result = 2;
                }
            }
            catch (Exception)
            {
                result = 3;
            }
            return result;
        }

        // The complement (catch everything except the listed types): a conjunction of negated type tests, which
        // Stage 691's filter formulas express exactly.
        public static int Complement(int kind)
        {
            int result = 10;
            try
            {
                try
                {
                    Fail(kind);
                    result = 1;
                }
                catch (Exception ex) when (IsCritical(ex))
                {
                    result = 2;
                }
            }
            catch (Exception)
            {
                result = 3;
            }
            return result;
        }
    }

    public static class Kernels
    {
        public static int NegatedPredicate()
        {
            int packed = 0;
            for (int kind = 0; kind <= 4; kind++) packed = packed * 10 + Filters.Negated(kind);
            return packed;
        }

        public static int PlainPredicate()
        {
            int packed = 0;
            for (int kind = 4; kind <= 7; kind++) packed = packed * 10 + Filters.Plain(kind);
            return packed;
        }

        public static int InlineSix()
        {
            int packed = 0;
            for (int kind = 0; kind <= 4; kind++) packed = packed * 10 + Filters.Inline(kind);
            return packed;
        }

        public static int ComplementPredicate()
        {
            int packed = 0;
            for (int kind = 0; kind <= 4; kind++) packed = packed * 10 + Filters.Complement(kind);
            return packed;
        }
    }
}
