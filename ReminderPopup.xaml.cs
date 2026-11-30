using System.Diagnostics;
using System.Windows;

namespace FamilyDocs;

public partial class ReminderPopup : Window
{
    /// <summary>Called at Windows start-up. Shows a small notice only if something is expiring.</summary>
    public static bool ShowIfNeeded()
    {
        var cache = Vault.ReadReminderCache();
        if (cache == null) return false;
        int expired = cache.Dates.Count(d => Expiry.Of(d, cache.Days) == Expiry.State.Expired);
        int soon = cache.Dates.Count(d => Expiry.Of(d, cache.Days) == Expiry.State.Soon);
        if (expired + soon == 0) return false;

        var parts = new List<string>();
        if (soon > 0) parts.Add(soon == 1 ? Loc.F("مستند هينتهي قريب (خلال {0} يوم)", cache.Days) : Loc.F("{0} مستندات هتنتهي خلال {1} يوم", soon, cache.Days));
        if (expired > 0) parts.Add(expired == 1 ? Loc.T("مستند منتهي") : Loc.F("{0} مستندات منتهية", expired));
        var popup = new ReminderPopup();
        popup.Message.Text = Loc.F("عندك {0}. افتح البرنامج عشان تشوفهم وتجددهم.", string.Join(Loc.T(" و"), parts));
        Application.Current.MainWindow = popup;
        Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
        popup.Show();
        return true;
    }

    public ReminderPopup()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 8;
            Top = wa.Bottom - ActualHeight - 8;
        };
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true }); } catch { }
        Close();
    }
}
