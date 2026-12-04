using System;
using System.Runtime.Versioning;

namespace SpanContains
{
    // MemoryExtensions.Contains<T>(ReadOnlySpan<T>, T) (CoreLib MethodDef 6509) reinterprets the span through
    // MemoryMarshal.GetReference and Unsafe.As<char, short>. FrameworkName..ctor calls it for ','. The cases
    // compare char spans over strings, arrays and slices, with one and two needles.
    public static class Probe
    {
        // Found, missing, and the last unit.
        public static int ContainsString()
        {
            ReadOnlySpan<char> text = "alpha,beta".AsSpan();
            return (text.Contains(',') ? 1 : 0) + (text.Contains(';') ? 10 : 0) + (text.Contains('a') ? 100 : 0);
        }

        // An empty span contains nothing, including the default char.
        public static int ContainsEmpty()
        {
            ReadOnlySpan<char> text = default;
            return (text.Contains('\0') ? 1 : 0) + ("".AsSpan().Contains('x') ? 10 : 0) + text.Length;
        }

        // A slice excludes the units outside it.
        public static int ContainsSlice()
        {
            ReadOnlySpan<char> text = "x=1;y=2".AsSpan();
            return (text.Slice(0, 3).Contains(';') ? 1 : 0) + (text.Slice(3).Contains(';') ? 10 : 0) +
                (text.Slice(4).Contains('x') ? 100 : 0);
        }

        // A span over a char[] sees later stores to the array.
        public static int ContainsArray()
        {
            char[] units = { 'a', 'b', 'c' };
            ReadOnlySpan<char> view = units;
            bool before = view.Contains('z');
            units[1] = 'z';
            return (before ? 1 : 0) + (view.Contains('z') ? 10 : 0);
        }

        // Units above 0x7f and surrogates compare as UTF-16 code units.
        public static int ContainsWide()
        {
            ReadOnlySpan<char> text = "café 😀".AsSpan();
            return (text.Contains('é') ? 1 : 0) + (text.Contains('\ude00') ? 10 : 0) + (text.Contains('É') ? 100 : 0);
        }

        // ContainsAny with two needles.
        public static int ContainsAnyTwo()
        {
            ReadOnlySpan<char> text = "key=value".AsSpan();
            return (text.ContainsAny('=', ':') ? 1 : 0) + (text.ContainsAny(';', ':') ? 10 : 0);
        }

        // IndexOfAny with three needles (CoreLib 6602, a startup trap), including units above 0x7f.
        public static int IndexOfAnyThree()
        {
            ReadOnlySpan<char> path = "C:/dir\\file.txt".AsSpan();
            return path.IndexOfAny('\\', '/', ':') * 100 + path.Slice(3).IndexOfAny('.', '\u00e9', 'x') * 10 +
                ("abc".AsSpan().IndexOfAny('x', 'y', 'z') + 1);
        }

        // IndexOfAny over a span of needles (CoreLib 6604): one, two, three, five and zero needles; a stackalloc'd view.
        public static int IndexOfAnySpan()
        {
            ReadOnlySpan<char> text = "key=value;other".AsSpan();
            Span<char> needles = stackalloc char[5];
            "#;=,!".AsSpan().CopyTo(needles);
            return text.IndexOfAny(";".AsSpan()) * 10000 + text.IndexOfAny("=;".AsSpan()) * 1000 +
                text.IndexOfAny("xyv".AsSpan()) * 100 + text.IndexOfAny(needles) * 10 +
                (text.IndexOfAny(ReadOnlySpan<char>.Empty) + 1) + ("abc".AsSpan().IndexOfAny("xyz".AsSpan()) + 1) * 3;
        }

        private static int Code(Exception e)
        {
            if (e is TypeInitializationException t) return 1000 + (t.InnerException is null ? 0 : Code(t.InnerException));
            if (e is ArgumentOutOfRangeException) return -1;
            if (e is ArgumentNullException) return -2;
            if (e is ArgumentException) return -3;
            if (e is NullReferenceException) return -4;
            if (e is IndexOutOfRangeException) return -5;
            if (e is InvalidCastException) return -6;
            if (e is OverflowException) return -7;
            if (e is InvalidOperationException) return -8;
            if (e is PlatformNotSupportedException) return -9;
            if (e is NotSupportedException) return -10;
            if (e is DllNotFoundException) return -21;
            if (e is EntryPointNotFoundException) return -22;
            if (e is TypeLoadException) return -23;
            if (e is InvalidProgramException) return -24;
            return -99;
        }

        private static int MinMax<T>(ReadOnlySpan<T> values) where T : struct, System.Numerics.INumber<T>, System.Numerics.IMinMaxValue<T>
        {
            T min = T.MaxValue, max = T.MinValue;
            foreach (T value in values) { min = T.Min(min, value); max = T.Max(max, value); }
            return int.CreateChecked(max) * 1000 + int.CreateChecked(min);
        }

        private static uint Range<T>(T min, T max) where T : struct, System.Numerics.INumber<T> => uint.CreateChecked(max - min) + 1;

        public static int SvMinMax() { try { return MinMax("4071".AsSpan()); } catch (Exception e) { return Code(e); } }

        public static int SvRange() { try { return (int)Range('0', '9') * 10 + int.CreateChecked('7' - '0'); } catch (Exception e) { return Code(e); } }

        public static int SvSeenClear()
        {
            try { Span<bool> seen = stackalloc bool[256]; seen = seen.Slice(0, 10); seen.Clear(); seen[3] = true; return seen.Length * 10 + (seen[3] ? 1 : 0); }
            catch (Exception e) { return Code(e); }
        }

        public static int SvContainsFalse()
        {
            try { bool[] flags = { true, false, true }; return ((ReadOnlySpan<bool>)flags).Contains(false) ? 1 : 2; }
            catch (Exception e) { return Code(e); }
        }

        private static bool IsValue<T>() => typeof(T).IsValueType;

        private static unsafe int SizeOf<T>() where T : unmanaged => sizeof(T);

        public static int SvTypeChecks()
        {
            try { return (IsValue<bool>() ? 1 : 0) + (IsValue<string>() ? 10 : 0) + SizeOf<bool>() * 100 + SizeOf<long>() * 1000; }
            catch (Exception e) { return Code(e); }
        }

        public static int SvBitCast()
        {
            try { return System.Runtime.CompilerServices.Unsafe.BitCast<bool, byte>(true) + 10; }
            catch (Exception e) { return Code(e); }
        }

        public static int SvSeen()
        {
            try
            {
                Span<bool> seen = stackalloc bool[256];
                seen = seen.Slice(0, 10);
                seen.Clear();
                for (int i = 0; i < 10; i++) seen[i] = i != 4;
                return (((ReadOnlySpan<bool>)seen).Contains(false) ? 1 : 0) + seen.Length * 10;
            }
            catch (Exception e) { return Code(e); }
        }

        public static int SvCreateVowels()
        {
            try { return System.Buffers.SearchValues.Create("aeiou").Contains('e') ? 1 : 2; } catch (Exception e) { return Code(e); }
        }

        public static int SvCreateDigits()
        {
            try { return System.Buffers.SearchValues.Create("0123456789").Contains('5') ? 1 : 2; } catch (Exception e) { return Code(e); }
        }

        public static int SvIndexVowels()
        {
            try { var v = System.Buffers.SearchValues.Create("aeiou"); return "xyz7 quick".AsSpan().IndexOfAny(v); } catch (Exception e) { return Code(e); }
        }

        public static int SvIndexDigits()
        {
            try { var v = System.Buffers.SearchValues.Create("0123456789"); return "xyz7 quick".AsSpan().IndexOfAny(v); } catch (Exception e) { return Code(e); }
        }

        // CoreLib's caller (Stage 642).
        public static int FrameworkNameParse()
        {
            var name = new FrameworkName(".NETFramework,Version=v4.8");
            return name.Version.Major * 100 + name.Version.Minor * 10 + name.Identifier.Length;
        }

        public static int FrameworkNameProfile()
        {
            var name = new FrameworkName(".NETFramework, Version=v4.0, Profile=Client");
            return name.Profile.Length * 1000 + name.Version.Major * 10 + name.Version.Minor;
        }
    }
}
