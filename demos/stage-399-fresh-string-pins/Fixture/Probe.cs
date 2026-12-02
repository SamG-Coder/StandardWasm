using System;

namespace FreshStringPins;

// Decision 0111: `fixed (char* p = s)` over a string this method just created, written through p.
// The string's only reference is the local, so the compiler copies it to native memory and writes
// the copy back into the string's characters at the end of the fixed block, as CoreLib's formatters
// rely on. Here the fresh string comes from `new string(char[])`, the user-code form of
// FastAllocateString. Each case returns a hash of the resulting string.
public static unsafe class Probe
{
    private static int Hash(string s)
    {
        int hash = s.Length;
        foreach (char c in s) hash = hash * 31 + c;
        return hash;
    }

    private static void Fill(char* destination, int count, char first)
    {
        for (int i = 0; i < count; i++) destination[i] = (char)(first + i);
    }

    public static int LoopWrites()
    {
        string s = new string(new char[6]);
        fixed (char* p = s)
        {
            for (int i = 0; i < 6; i++) p[i] = (char)('0' + (i * 7) % 10);
        }
        return Hash(s);
    }

    public static int HelperWrites()
    {
        string s = new string(new char[4]);
        fixed (char* p = s) { Fill(p, 4, 'w'); }
        return Hash(s);
    }

    public static int LengthWhilePinned()
    {
        string s = new string(new char[5]);
        fixed (char* p = s)
        {
            for (int i = 0; i < s.Length; i++) p[s.Length - 1 - i] = (char)('a' + i);
        }
        return Hash(s);
    }

    public static int NestedPins()
    {
        string first = new string(new char[3]);
        string second = new string(new char[2]);
        fixed (char* a = first)
        fixed (char* b = second)
        {
            Fill(a, 3, 'x');
            Fill(b, 2, 'Q');
        }
        return Hash(first) * 7 + Hash(second) + first.Length;
    }

    public static int Empty()
    {
        string s = new string(new char[0]);
        fixed (char* p = s) { }
        return Hash(s) + (ReferenceEquals(s, string.Empty) ? 1000 : 0);
    }

    public static int ReadAfterPin()
    {
        string s = new string(new char[3]);
        fixed (char* p = s) { p[0] = 'H'; p[1] = 'i'; p[2] = '!'; }
        return s[0] * 10000 + s[2] * 10 + s.Length;
    }
}
