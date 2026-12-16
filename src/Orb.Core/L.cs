using System.Globalization;

namespace Orb.Core;

public enum AppLanguage
{
    System,
    English,
    Arabic,
}

public static class L
{
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentCulture;
    private static readonly bool SystemIsArabic = IsArabic(CultureInfo.CurrentUICulture);

    public static bool Rtl { get; private set; } = SystemIsArabic;

    public static CultureInfo Culture { get; private set; } = CultureFor(SystemIsArabic);

    public static void Apply(AppLanguage language)
    {
        Rtl = language == AppLanguage.Arabic || language == AppLanguage.System && SystemIsArabic;
        Culture = CultureFor(Rtl);
    }

    public static string T(string text) => Rtl && ArabicText.Strings.TryGetValue(text, out var translated) ? translated : text;

    public static string F(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(format), args);

    public static string N(int count, string one, string other)
    {
        if (!Rtl || !ArabicText.Plurals.TryGetValue(other, out var forms)) return string.Format(CultureInfo.InvariantCulture, count == 1 ? one : other, count);
        var rest = count % 100;
        var form = count switch
        {
            1 => forms.One,
            2 => forms.Two,
            _ => rest is >= 3 and <= 10 ? forms.Few : rest >= 11 ? forms.Many : forms.Other,
        };
        return string.Format(CultureInfo.InvariantCulture, form, count);
    }

    public static bool HasRtl(string text)
    {
        foreach (var c in text)
        {
            if (IsRtl(c)) return true;
        }
        return false;
    }

    public static bool StartsRtl(string text)
    {
        foreach (var c in text)
        {
            if (IsRtl(c)) return true;
            if (char.IsLetter(c)) return false;
        }
        return false;
    }

    private static bool IsRtl(char c) => c is >= '֐' and <= 'ࣿ' && !char.IsDigit(c) || c is >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻾';

    private static bool IsArabic(CultureInfo culture) => culture.TwoLetterISOLanguageName == "ar";

    private static CultureInfo CultureFor(bool arabic)
    {
        if (arabic == IsArabic(SystemCulture)) return SystemCulture;
        var culture = (CultureInfo)CultureInfo.GetCultureInfo(arabic ? "ar" : "en-US").Clone();
        culture.DateTimeFormat.ShortTimePattern = SystemCulture.DateTimeFormat.ShortTimePattern;
        return culture;
    }
}
