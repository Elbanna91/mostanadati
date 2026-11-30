using System.Windows;
using Microsoft.Win32;

namespace FamilyDocs;

public partial class SetupWindow : Window
{
    public bool Restored { get; private set; }
    public bool LanguageChanged { get; private set; }

    public SetupWindow()
    {
        InitializeComponent();
        var active = Loc.IsEnglish ? EnBtn : ArBtn;
        active.Style = (Style)FindResource("PrimaryButton");
        Loaded += (_, _) => Pass1.Focus();
    }

    private void Arabic_Click(object sender, RoutedEventArgs e) => SwitchLanguage("ar");
    private void English_Click(object sender, RoutedEventArgs e) => SwitchLanguage("en");

    private void SwitchLanguage(string code)
    {
        if (Loc.Code == code) return;
        Loc.Save(code);
        LanguageChanged = true;  // app restarts in the new language
        DialogResult = true;
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (PassPanel == null) return;
        PassPanel.IsEnabled = WithPass.IsChecked == true;
        PassPanel.Opacity = PassPanel.IsEnabled ? 1 : 0.45;
    }

    private void ShowError(string text)
    {
        Error.Text = text;
        Error.Visibility = Visibility.Visible;
        Anim.Shake(Error);
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        string password = null;
        if (WithPass.IsChecked == true)
        {
            if (Pass1.Password.Length < 4) { ShowError(Loc.T("الباسورد لازم يكون 4 حروف أو أرقام على الأقل.")); return; }
            if (Pass1.Password != Pass2.Password) { ShowError(Loc.T("الباسوردين مش زي بعض، اكتبهم تاني.")); return; }
            password = Pass1.Password;
        }
        try
        {
            Cursor = System.Windows.Input.Cursors.Wait;
            if (!Loc.HasSavedLanguage) Loc.Save(Loc.Code);
            Vault.CreateNew(password);
            StartupReg.Set(RemindStartup.IsChecked == true);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("مش قادر أجهز البرنامج:") + " " + ex.Message);
        }
        finally { Cursor = null; }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Loc.T("اختار ملف النسخة الاحتياطية"), Filter = Loc.T("نسخة احتياطية") + " (*.fdbak)|*.fdbak" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            if (!Loc.HasSavedLanguage) Loc.Save(Loc.Code);
            Vault.RestoreBackup(dlg.FileName);
            StartupReg.Set(RemindStartup.IsChecked == true);
            Msg.Info(Loc.T("تم استرجاع النسخة الاحتياطية بنجاح. البرنامج هيفتح دلوقتي."));
            Restored = true;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("مش قادر أسترجع النسخة:") + " " + ex.Message);
        }
    }
}
