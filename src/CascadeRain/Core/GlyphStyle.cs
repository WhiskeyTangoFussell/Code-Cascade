using System.Globalization;

namespace CascadeRain;

/// Which characters rain down, in menu order. Raw values are persisted, so don't rename cases.
public enum GlyphStyle
{
    Alphanumeric, Hex, Binary, Unicode, Katakana, Everything,
}

public static class GlyphStyles
{
    public static string RawValue(this GlyphStyle style) => RawValues.Of(style);

    public static GlyphStyle? Parse(string? raw) => RawValues.Parse<GlyphStyle>(raw);

    public static string DisplayName(this GlyphStyle style) =>
        style == GlyphStyle.Hex ? "Hexadecimal" : style.ToString();

    public static char[] Characters(this GlyphStyle style) => style switch
    {
        GlyphStyle.Hex => [.. Digits, .. "ABCDEF"],
        GlyphStyle.Binary => ['0', '1'],
        GlyphStyle.Unicode => [.. WorldLetters, .. HalfWidthKatakana, .. Digits],
        GlyphStyle.Katakana => HalfWidthKatakana,
        GlyphStyle.Everything => [.. HalfWidthKatakana, .. LatinCapitals, .. Digits, .. Symbols, .. WorldLetters],
        _ => [.. LatinCapitals, .. Digits],
    };

    /// Characters also drawn flipped left-to-right, in addition to `Characters`.
    public static char[] MirroredCharacters(this GlyphStyle style) =>
        style is GlyphStyle.Katakana or GlyphStyle.Everything ? HalfWidthKatakana : [];

    private static char[] Span(int first, int last) =>
        Enumerable.Range(first, last - first + 1).Select(c => (char)c).ToArray();

    private static readonly char[] HalfWidthKatakana = Span(0xFF66, 0xFF9D);
    private static readonly char[] Digits = "0123456789".ToCharArray();
    private static readonly char[] LatinCapitals = "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();
    private static readonly char[] Symbols = ":.\"=*+-<>|¦".ToCharArray();

    /// Letters from Latin (accented), Greek, Cyrillic, Hebrew, Arabic, Armenian,
    /// Georgian and Runic. Only standalone letters are kept: combining marks and
    /// vowel signs can't stand alone in a cell. Wide CJK/Hangul are left out
    /// because the widest glyph sets every column's pitch.
    private static readonly char[] WorldLetters =
    [
        .. new[]
        {
            (0xC0, 0x17F),     // Latin-1 Supplement + Latin Extended-A
            (0x391, 0x3C9),    // Greek
            (0x400, 0x45F),    // Cyrillic
            (0x5D0, 0x5EA),    // Hebrew
            (0x621, 0x64A),    // Arabic
            (0x531, 0x586),    // Armenian
            (0x10D0, 0x10FA),  // Georgian
            (0x16A0, 0x16EA),  // Runic
        }
        .SelectMany(range => Span(range.Item1, range.Item2))
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) is
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.OtherLetter),
    ];
}
