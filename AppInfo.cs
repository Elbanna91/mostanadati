namespace FamilyDocs;

/// <summary>Ownership / copyright shown across the app.</summary>
public static class AppInfo
{
    public const string Owner = "HassanElbanna";
    public const int Year = 2026;
    public const string Version = "2.0.2";

    /// <summary>"© 2026 HassanElbanna — جميع الحقوق محفوظة"</summary>
    public static string Copyright => $"© {Year} {Owner} — {Loc.T("جميع الحقوق محفوظة")}";

    public static string Short => $"© {Year} {Owner}";
}
