using System.Windows;
using Microsoft.Win32;

namespace FamilyDocs;

public partial class SettingsWindow : Window
{
    private static readonly int[] DayOptions = { 7, 15, 30, 60, 90, 180 };
    private readonly bool _loading = true;

    public SettingsWindow()
    {
        InitializeComponent();
        var s = Vault.Data.Settings;
        DaysBox.ItemsSource = DayOptions.Select(d => Loc.F("{0} يوم", d)).ToList();
        DaysBox.SelectedIndex = Math.Max(0, Array.IndexOf(DayOptions, s.ReminderDays) is var i && i >= 0 ? i : 2);
        StartupCheck.IsChecked = StartupReg.IsEnabled();
        AutoBackupCheck.IsChecked = s.AutoBackup;
        AboutText.Text = Loc.F("مستنداتي — إصدار {0}", AppInfo.Version) + "\n" + AppInfo.Copyright + "\n\n" + Loc.T("البيانات محفوظة على جهازك بس، في:") + "\n" + Paths.Root;
        (Loc.IsEnglish ? EnBtn : ArBtn).Style = (Style)FindResource("PrimaryButton");
        foreach (var space in Vault.Data.Spaces)
        {
            var b = new System.Windows.Controls.Button { Content = space.Name, Margin = new Thickness(0, 0, 8, 8), Tag = space };
            b.Click += (_, _) => ListEditorWindow.EditDocTypes(this, (Space)b.Tag);
            TypesPanel.Children.Add(b);
        }
        RefreshSecurity();
        RefreshBackup();
        _loading = false;
    }

    private void RefreshSecurity()
    {
        bool enc = Vault.IsEncrypted;
        SecurityStatus.Text = enc
            ? Loc.T("✔ البرنامج محمي بباسورد، وكل المستندات متشفّرة.")
            : Loc.T("البرنامج مش محمي بباسورد. أي حد يفتح الجهاز يقدر يشوف المستندات.");
        SecurityStatus.Foreground = (System.Windows.Media.Brush)FindResource(enc ? "SuccessBrush" : "WarningBrush");
        CreatePassBtn.Visibility = enc ? Visibility.Collapsed : Visibility.Visible;
        ChangePassBtn.Visibility = RemovePassBtn.Visibility = enc ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshBackup()
    {
        var s = Vault.Data.Settings;
        BackupFolderBox.Text = s.BackupFolder ?? "";
        LastBackupText.Text = s.LastBackup.HasValue
            ? Loc.F("آخر نسخة احتياطية: {0} — {1}", Text.Date(s.LastBackup.Value), s.LastBackup.Value.ToString("t", Text.Culture))
            : Loc.T("لسه معملتش أي نسخة احتياطية.");
    }

    private void CreatePass_Click(object sender, RoutedEventArgs e)
    {
        if (new PasswordDialog(PasswordDialog.Mode.Create) { Owner = this }.ShowDialog() == true)
        {
            RefreshSecurity();
            Msg.Info(Loc.T("تمام! البرنامج دلوقتي محمي بالباسورد، وكل المستندات اتشفّرت."));
        }
    }

    private void ChangePass_Click(object sender, RoutedEventArgs e)
    {
        if (new PasswordDialog(PasswordDialog.Mode.Change) { Owner = this }.ShowDialog() == true)
            Msg.Info(Loc.T("تم تغيير الباسورد."));
    }

    private void RemovePass_Click(object sender, RoutedEventArgs e)
    {
        if (new PasswordDialog(PasswordDialog.Mode.Remove) { Owner = this }.ShowDialog() == true)
        {
            RefreshSecurity();
            Msg.Info(Loc.T("تم إلغاء الباسورد."));
        }
    }

    private void Days_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || DaysBox.SelectedIndex < 0) return;
        Vault.Data.Settings.ReminderDays = DayOptions[DaysBox.SelectedIndex];
        Vault.Save();
    }

    private void Startup_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) StartupReg.Set(StartupCheck.IsChecked == true);
    }

    private void AutoBackup_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Vault.Data.Settings.AutoBackup = AutoBackupCheck.IsChecked == true;
        Vault.Save();
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("اختار فولدر النسخ الاحتياطي") };
        if (dlg.ShowDialog(this) != true) return;
        Vault.Data.Settings.BackupFolder = dlg.FolderName;
        Vault.Save();
        RefreshBackup();
    }

    private async void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        var s = Vault.Data.Settings;
        if (string.IsNullOrEmpty(s.BackupFolder))
        {
            ChooseFolder_Click(sender, e);
            if (string.IsNullOrEmpty(s.BackupFolder)) return;
        }
        try
        {
            Cursor = System.Windows.Input.Cursors.Wait;
            var folder = s.BackupFolder;
            var file = await Task.Run(() => Vault.CreateBackup(folder));
            s.LastBackup = DateTime.Now;
            Vault.Save();
            RefreshBackup();
            Msg.Info(Loc.T("تم عمل النسخة الاحتياطية:") + "\n" + file);
        }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أعمل النسخة الاحتياطية:") + " " + ex.Message); }
        finally { Cursor = null; }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Loc.T("اختار ملف النسخة الاحتياطية"), Filter = Loc.T("نسخة احتياطية") + " (*.fdbak)|*.fdbak" };
        if (dlg.ShowDialog(this) != true) return;
        if (!Msg.Confirm(Loc.T("الاسترجاع هيمسح كل البيانات الموجودة دلوقتي ويحط مكانها البيانات اللي في النسخة الاحتياطية.") + "\n\n" +
                         Loc.T("لو النسخة عليها باسورد، هتحتاج الباسورد اللي كان وقتها.") + "\n\n" + Loc.T("متأكد؟"))) return;
        try
        {
            // safety copy of the current data first
            var safety = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mostanadati-Before-Restore");
            Vault.CreateBackup(safety);
            Vault.RestoreBackup(dlg.FileName);
            Msg.Info(Loc.T("تم الاسترجاع. البرنامج هيقفل ويفتح تاني.") + "\n\n" + Loc.T("(احتفظت لك بنسخة من بياناتك القديمة في فولدر Documents باسم Mostanadati-Before-Restore)"));
            App.Restart();
        }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أسترجع النسخة:") + " " + ex.Message); }
    }

    private void Arabic_Click(object sender, RoutedEventArgs e) => SwitchLanguage("ar");
    private void English_Click(object sender, RoutedEventArgs e) => SwitchLanguage("en");

    private void SwitchLanguage(string code)
    {
        if (Loc.Code == code) return;
        Loc.Save(code);
        App.Restart();
    }

    private void EditRelations_Click(object sender, RoutedEventArgs e) => ListEditorWindow.EditRelations(this);

    private void OpenData_Click(object sender, RoutedEventArgs e) => Files.Open(Paths.Root);
}
