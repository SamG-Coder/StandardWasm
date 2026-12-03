using System;
using System.Collections.Generic;

namespace CoreArrayDataReferences
{
    // Each kernel reaches CoreLib code that takes MemoryMarshal.GetArrayDataReference<T>(T[]) inside a
    // generic method (Array.Copy, Array.Fill, Array.Clear, List<T>.ToArray), with T an int, uint, long or char.
    public static class Kernels
    {
        public static int CopyLongs()
        {
            var source = new long[] { 7, 8 };
            var target = new long[2];
            Array.Copy(source, target, 2);
            return (int)(target[0] + target[1]);
        }

        public static int FillCharacters()
        {
            var characters = new char[3];
            Array.Fill(characters, 'x');
            return characters[2];
        }

        public static int FillIntegers()
        {
            var values = new int[4];
            Array.Fill(values, 9);
            return values[0] + values[3];
        }

        public static int ClearIntegers()
        {
            var values = new[] { 1, 2, 3 };
            Array.Clear(values);
            return values[0] + values[1] + values[2];
        }

        public static int ListToArray()
        {
            var list = new List<int> { 3, 4 };
            return list.ToArray()[1];
        }

        public static int CopyUnsigned()
        {
            var source = new uint[] { 1, 2, 3 };
            var target = new uint[3];
            Array.Copy(source, 1, target, 0, 2);
            return (int)(target[0] * 10 + target[1]);
        }
    }
}
