using System.Diagnostics;
using System.Globalization;
using System.Windows;

namespace FamilyDocs;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // language first: it decides texts, right-to-left / left-to-right and date format
        Loc.Init(e.Args);
        var culture = Loc.Culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(Loc.XmlLang));

        if (e.Args.Contains("--shots")) Anim.Enabled = false;
        Anim.RegisterWindowAnimation();

        DispatcherUnhandledException += (_, ex) =>
        {
            Msg.Error(Loc.T("حصلت مشكلة غير متوقعة:") + "\n\n" + ex.Exception.Message);
            ex.Handled = true;
        };

        if (e.Args.Contains("--selftest"))
        {
            SelfTest.Run(e.Args.SkipWhile(a => a != "--selftest").Skip(1).FirstOrDefault() ?? "selftest.txt");
            Shutdown();
            return;
        }

        if (e.Args.Contains("--shots"))
        {
            var dir = e.Args.SkipWhile(a => a != "--shots").Skip(1).FirstOrDefault() ?? "shots";
            Dispatcher.InvokeAsync(async () =>
            {
                try { await SelfTest.Shots(dir); }
                catch (Exception ex) { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); }
                Shutdown();
            });
            return;
        }

        if (e.Args.Contains("--remind"))
        {
            if (!ReminderPopup.ShowIfNeeded()) Shutdown();
            return;
        }

        Vault.CleanTemp();
        if (StartupReg.IsEnabled()) StartupReg.Set(true); // keeps the path right after an update/rename

        if (!Vault.Exists)
        {
            var setup = new SetupWindow();
            if (setup.ShowDialog() != true) { Shutdown(); return; }
            if (setup.Restored || setup.LanguageChanged) { Restart(); return; }
        }
        else if (Vault.ReadAuth().Encrypted)
        {
            var login = new LoginWindow();
            if (login.ShowDialog() != true) { Shutdown(); return; }
        }
        else
        {
            Vault.LoadPlain();
        }

        var main = new MainWindow();
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Vault.CleanTemp();
        base.OnExit(e);
    }

    public static void Restart()
    {
        Vault.CleanTemp();
        Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true });
        Current.Shutdown();
    }
}
