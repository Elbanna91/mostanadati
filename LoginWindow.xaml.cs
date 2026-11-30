using System.Windows;

namespace FamilyDocs;

public partial class LoginWindow : Window
{
    private int _fails;

    public LoginWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Pass.Focus();
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        var pw = Pass.Password;
        LoginBtn.IsEnabled = false;
        LoginBtn.Content = Loc.T("لحظة...");
        bool ok;
        try { ok = await Task.Run(() => Vault.Unlock(pw)); }
        catch (Exception ex)
        {
            Error.Text = Loc.T("مشكلة في قراءة البيانات:") + " " + ex.Message;
            Error.Visibility = Visibility.Visible;
            LoginBtn.IsEnabled = true;
            LoginBtn.Content = Loc.T("دخول");
            return;
        }
        if (ok) { DialogResult = true; return; }

        _fails++;
        if (_fails >= 3) await Task.Delay(1500 * (_fails - 2)); // slow down guessing
        Error.Text = Loc.T("الباسورد غلط، جرّب تاني.");
        Anim.Shake(Pass);
        Error.Visibility = Visibility.Visible;
        Pass.Clear();
        Pass.Focus();
        LoginBtn.IsEnabled = true;
        LoginBtn.Content = Loc.T("دخول");
    }

    private void Forgot_Click(object sender, RoutedEventArgs e) =>
        Msg.Info(Loc.T("للأسف الباسورد مش ممكن يترجع — ده اللي بيخلّي مستنداتك في أمان.") + "\n\n" +
                 Loc.T("جرّب الباسوردات اللي ممكن تكون استخدمتها، واتأكد إن لغة الكيبورد (عربي/إنجليزي) صح."));
}
