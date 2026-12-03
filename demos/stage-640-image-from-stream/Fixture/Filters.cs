using System;
using System.IO;

namespace FromStreamFixture
{
    // Exception filters that test only the exception's type, as Image.GetAnimatedGifRawData's does on the
    // Image.FromStream path: `catch (Exception e) when (e is A or B or ...)`. Each kernel throws eight
    // exception types through one filter and records which clause caught each, in base 10.
    // - Derived types match their base (EndOfStreamException is an IOException, ArgumentNullException an
    //   ArgumentException).
    // - IL order wins: ObjectDisposedException is also an InvalidOperationException, and the filter before
    //   the InvalidOperationException clause takes it.
    // - A type no alternative names falls through to the next clause, or out to the caller.
    public static partial class Kernels
    {
        const int Kinds = 8;

        static void Raise(int kind)
        {
            switch (kind)
            {
                case 0: throw new UnauthorizedAccessException();
                case 1: throw new DirectoryNotFoundException();
                case 2: throw new EndOfStreamException();
                case 3: throw new NotSupportedException();
                case 4: throw new ObjectDisposedException("stream");
                case 5: throw new ArgumentNullException("value");
                case 6: throw new InvalidOperationException();
                default: throw new FormatException();
            }
        }

        // The six types of Image.GetAnimatedGifRawData's filter.
        static int SixTypes(int kind)
        {
            try { Raise(kind); return 0; }
            catch (Exception e) when (e is UnauthorizedAccessException or DirectoryNotFoundException or IOException or
                NotSupportedException or ObjectDisposedException or ArgumentException) { return 1; }
            catch (InvalidOperationException) { return 2; }
            catch (Exception) { return 3; }
        }

        static int ThreeTypes(int kind)
        {
            try { Raise(kind); return 0; }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is NotSupportedException) { return 4; }
            catch (Exception) { return 5; }
        }

        // The only clause is the filter: an unmatched exception leaves the method.
        static int OnlyFilter(int kind)
        {
            try { Raise(kind); return 0; }
            catch (Exception e) when (e is UnauthorizedAccessException or ObjectDisposedException or FormatException) { return 6; }
        }

        static int Unmatched(int kind)
        {
            try { return OnlyFilter(kind); }
            catch (Exception) { return 7; }
        }

        public static long FilterSixTypes() { long result = 0; for (int kind = 0; kind < Kinds; kind++) result = result * 10 + SixTypes(kind); return result; }
        public static long FilterThreeTypes() { long result = 0; for (int kind = 0; kind < Kinds; kind++) result = result * 10 + ThreeTypes(kind); return result; }
        public static long FilterUnmatchedLeavesMethod() { long result = 0; for (int kind = 0; kind < Kinds; kind++) result = result * 10 + Unmatched(kind); return result; }
    }
}
