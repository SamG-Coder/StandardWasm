using System;
using System.Buffers;
using System.Text;

namespace AsciiChangeCase
{
    // System.Text.Ascii.ToUpper/ToLower over char spans. Each case folds the OperationStatus, the
    // written count and the whole destination (including what lies past the written count) into one Int32.
    public static class Probe
    {
        private static int Fold(OperationStatus status, int written, ReadOnlySpan<char> destination)
        {
            int hash = (int)status * 1000 + written;
            for (int i = 0; i < destination.Length; i++) hash = hash * 31 + destination[i];
            return hash;
        }

        // String.ToCharArray reads _firstChar by address, which is unsupported; copy unit by unit instead.
        private static char[] Chars(string text)
        {
            var result = new char[text.Length];
            for (int i = 0; i < text.Length; i++) result[i] = text[i];
            return result;
        }

        // MemoryExtensions.AsSpan(array, start, length) is unsupported; the conversion and Slice are not.
        private static Span<char> All(char[] buffer) => buffer;

        private static void Mark(Span<char> destination)
        {
            for (int i = 0; i < destination.Length; i++) destination[i] = '#';
        }

        private static int Upper(string source, int capacity)
        {
            Span<char> destination = new char[capacity];
            Mark(destination);
            OperationStatus status = Ascii.ToUpper(source, destination, out int written);
            return Fold(status, written, destination);
        }

        private static int Lower(string source, int capacity)
        {
            Span<char> destination = new char[capacity];
            Mark(destination);
            OperationStatus status = Ascii.ToLower(source, destination, out int written);
            return Fold(status, written, destination);
        }

        // Done: every unit is ASCII and fits; letters change, digits and punctuation do not.
        public static int UpperDone() => Upper("Hello, World! az AZ @[`{ 09", 27);
        public static int LowerDone() => Lower("Hello, World! az AZ @[`{ 09", 30);

        // InvalidData: conversion stops at the first non-ASCII unit, short and vector-length inputs.
        public static int UpperInvalidShort() => Upper("abcédef", 10);
        public static int UpperInvalidLong() => Upper("abcdefghijklmnopqrstuvwxyz0123456789abcdefghĀijklmnop", 60);
        public static int LowerInvalidLong() => Lower("ABCDEFGHIJKLMNOPQRSTUVWXYZ\u007fABCDEFGHIJKLMNOPQÀRSTUVW", 60);

        // DestinationTooSmall: only the destination's length converts; a non-ASCII unit inside it still wins.
        public static int UpperTooSmall() => Upper("abcdefghij", 4);
        public static int UpperTooSmallInvalid() => Upper("abÿcdefgh", 5);
        public static int LowerEmptyDestination() => Lower("ABC", 0);
        public static int UpperEmptySource() => Upper("", 3);

        // A stackalloc (native) destination.
        public static int NativeDestination()
        {
            Span<char> destination = stackalloc char[8];
            Mark(destination);
            OperationStatus status = Ascii.ToLower("MiXeD", destination, out int written);
            return Fold(status, written, destination);
        }

        // Overlapping spans throw InvalidOperationException; disjoint slices of one array do not.
        public static int Overlapping()
        {
            char[] buffer = Chars("abcdefgh");
            try
            {
                Ascii.ToUpper(All(buffer).Slice(0, 4), All(buffer).Slice(2, 4), out _);
                return -1;
            }
            catch (InvalidOperationException)
            {
                return new string(buffer) == "abcdefgh" ? 7 : 8; // the buffer is unchanged
            }
        }

        public static int DisjointSlices()
        {
            char[] buffer = Chars("abcdEFGH");
            OperationStatus status = Ascii.ToUpper(All(buffer).Slice(0, 4), All(buffer).Slice(4, 4), out int written);
            return Fold(status, written, buffer);
        }

        public static int EmptyOverlap()
        {
            char[] buffer = Chars("abcd");
            OperationStatus status = Ascii.ToUpper(All(buffer).Slice(1, 0), All(buffer).Slice(0, 4), out int written);
            return Fold(status, written, buffer);
        }

        // In-place variants.
        public static int UpperInPlace()
        {
            char[] buffer = Chars("mixed Case 123 étail");
            OperationStatus status = Ascii.ToUpperInPlace(buffer, out int written);
            return Fold(status, written, buffer);
        }

        public static int LowerInPlaceDone()
        {
            char[] buffer = Chars("ALL ASCII [\\]^_ TEXT");
            OperationStatus status = Ascii.ToLowerInPlace(buffer, out int written);
            return Fold(status, written, buffer);
        }
    }
}
