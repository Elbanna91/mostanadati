using System.Windows;

namespace FamilyDocs;

public partial class PasswordDialog : Window
{
    public enum Mode { Create, Change, Remove }
    private readonly Mode _mode;

    public PasswordDialog(Mode mode)
    {
        InitializeComponent();
        _mode = mode;
        switch (mode)
        {
            case Mode.Create:
                Header.Text = Loc.T("عمل باسورد للبرنامج");
                CurrentPanel.Visibility = Visibility.Collapsed;
                Info.Text = Loc.T("كل المستندات الموجودة هتتشفّر دلوقتي، وده ممكن ياخد ثواني.");
                Info.Visibility = Visibility.Visible;
                break;
            case Mode.Change:
                Header.Text = Loc.T("تغيير الباسورد");
                break;
            case Mode.Remove:
                Header.Text = Loc.T("إلغاء الباسورد");
                NewPanel.Visibility = Visibility.Collapsed;
                Info.Text = Loc.T("المستندات هترجع من غير تشفير، وأي حد يفتح البرنامج على الجهاز ده هيقدر يشوفها.");
                Info.Visibility = Visibility.Visible;
                OkBtn.Content = Loc.T("إلغاء الباسورد");
                break;
        }
        Loaded += (_, _) => { if (mode == Mode.Create) New1.Focus(); else Current.Focus(); };
    }

    private void Err(string t) { Error.Text = t; Error.Visibility = Visibility.Visible; }

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_mode != Mode.Create && !Vault.CheckPassword(Current.Password)) { Err(Loc.T("الباسورد الحالي غلط.")); return; }
        if (_mode != Mode.Remove)
        {
            if (New1.Password.Length < 4) { Err(Loc.T("الباسورد لازم يكون 4 حروف أو أرقام على الأقل.")); return; }
            if (New1.Password != New2.Password) { Err(Loc.T("الباسوردين الجداد مش زي بعض.")); return; }
        }
        OkBtn.IsEnabled = false;
        Cursor = System.Windows.Input.Cursors.Wait;
        try
        {
            var pw = New1.Password;
            if (_mode == Mode.Remove) await Task.Run(Vault.RemovePassword);
            else await Task.Run(() => Vault.SetPassword(pw));
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Err(Loc.T("حصلت مشكلة:") + " " + ex.Message);
            OkBtn.IsEnabled = true;
        }
        finally { Cursor = null; }
    }
}
