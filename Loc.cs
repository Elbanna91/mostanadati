using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace FamilyDocs;

/// <summary>
/// Arabic / English. The Arabic text is the key; <see cref="Strings.En"/> holds the English for each key.
/// In XAML: Text="{l:T 'إضافة شخص'}". In code: Loc.T("..."), Loc.F("... {0} ...", x).
/// </summary>
public static class Loc
{
    public static bool IsEnglish { get; private set; }
    public static FlowDirection Flow => IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
    public static string Code => IsEnglish ? "en" : "ar";

    private static string LangFile => Path.Combine(Paths.Root, "lang.txt");

    /// <summary>Reads the saved language (or a "--lang en" override for screenshots).</summary>
    public static void Init(string[] args)
    {
        var i = Array.IndexOf(args, "--lang");
        string code = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        if (code == null)
        {
            try { if (File.Exists(LangFile)) code = File.ReadAllText(LangFile).Trim(); } catch { }
        }
        IsEnglish = code == "en";
    }

    public static bool HasSavedLanguage => File.Exists(LangFile);

    public static void Save(string code)
    {
        Directory.CreateDirectory(Paths.Root);
        File.WriteAllText(LangFile, code);
        IsEnglish = code == "en";
    }

    public static string T(string ar)
    {
        if (!IsEnglish || string.IsNullOrEmpty(ar)) return ar;
        return Strings.En.TryGetValue(ar, out var en) ? en : ar;
    }

    public static string F(string ar, params object[] args) => string.Format(T(ar), args);

    public static CultureInfo Culture => IsEnglish ? new CultureInfo("en-GB") : new CultureInfo("ar-EG");
    public static XmlLanguage XmlLang => XmlLanguage.GetLanguage(IsEnglish ? "en-GB" : "ar-EG");
}

/// <summary>{l:T 'نص عربي'} – translated when the window loads.</summary>
[MarkupExtensionReturnType(typeof(string))]
public class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string key) { Key = key; }
    public string Key { get; set; }
    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}

/// <summary>{l:Flow} – RightToLeft in Arabic, LeftToRight in English.</summary>
[MarkupExtensionReturnType(typeof(FlowDirection))]
public class FlowExtension : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.Flow;
}
