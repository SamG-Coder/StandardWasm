using System;
using System.Collections.Generic;

namespace TypeCodes
{
    public enum Small : byte { One = 1 }
    public enum Wide : long { Big = 1L << 40 }
    public enum Plain { A, B }
    public enum Half : ushort { X = 2 }
    public sealed class Box { public int Value; }
    public struct Pair { public int Left, Right; }

    // Each case packs up to four TypeCodes as two decimal digits each, first code highest.
    public static class Probe
    {
        private static readonly Type Stored = typeof(Wide);

        private static int Pack(Type? a, Type? b, Type? c, Type? d) =>
            (((int)Type.GetTypeCode(a) * 100 + (int)Type.GetTypeCode(b)) * 100 + (int)Type.GetTypeCode(c)) * 100 +
            (int)Type.GetTypeCode(d);

        public static int Primitives() => Pack(typeof(bool), typeof(char), typeof(sbyte), typeof(byte));

        public static int Integers() => Pack(typeof(short), typeof(ushort), typeof(int), typeof(uint));

        public static int Wides() => Pack(typeof(long), typeof(ulong), typeof(float), typeof(double));

        public static int Specials() => Pack(typeof(decimal), typeof(DateTime), typeof(string), typeof(DBNull));

        public static int Enums() => Pack(typeof(Small), typeof(Wide), typeof(Plain), typeof(Half));

        public static int Objects() => Pack(typeof(object), typeof(Box), typeof(Pair), typeof(int[]));

        public static int Generics() => Pack(typeof(List<int>), typeof(int?), typeof(List<>), typeof(Enum));

        // A null literal is TypeCode.Empty (0); a Type parameter and a static Type field are descriptors too.
        public static int ThroughVariable() => Pack(null, Stored, Parameter(typeof(Small)), Parameter(null));

        private static Type? Parameter(Type? type) => type;

        public static int Literal() => (int)Type.GetTypeCode(null) * 100 + (int)Type.GetTypeCode(typeof(Guid));

        public static int Generic() => Of<int>() * 100 + Of<string>();

        private static int Of<T>() => (int)Type.GetTypeCode(typeof(T));
    }
}
