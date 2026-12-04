using System;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace TextEncodersWeb;

// Stage 883 (decision 0038 amendment): the 10.0.10 shared framework's System.Text.Encodings.Web references System.Runtime,
// System.Threading and System.Memory 9.0.0.0; they bind to the bundle's 10.0.0.0 framework assemblies, as on CoreCLR.

public static class Probe
{
    public static int BasicLatinRange() => UnicodeRanges.BasicLatin.FirstCodePoint * 1000 + UnicodeRanges.BasicLatin.Length;

    public static int CreatedRange()
    {
        UnicodeRange range = UnicodeRange.Create('a', 'z');
        return range.FirstCodePoint * 1000 + range.Length;
    }

    public static int SettingsCodePoints()
    {
        var settings = new TextEncoderSettings();
        settings.AllowCharacters('a', 'b', 'c', 'x');
        settings.AllowRange(UnicodeRange.Create('0', '9'));
        settings.ForbidCharacter('b');
        int count = 0, sum = 0;
        foreach (int codePoint in settings.GetAllowedCodePoints()) { count++; sum += codePoint; }
        return count * 10000 + sum;
    }

    public static int FirstUtf8ToEncode()
    {
        byte[] text = { (byte)'a', (byte)'b', (byte)'<', (byte)'c' };
        return HtmlEncoder.Default.FindFirstCharacterToEncodeUtf8(text);
    }
}
