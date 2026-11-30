using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace FamilyDocs;

public static class Msg
{
    private static string Caption => Loc.T("مستنداتي");
    private static MessageBoxOptions Rtl => Loc.IsEnglish ? MessageBoxOptions.None : MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    private static Window Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                                   ?? Application.Current?.MainWindow;

    public static void Info(string text) => Show(text, MessageBoxButton.OK, MessageBoxImage.Information);
    public static void Error(string text) => Show(text, MessageBoxButton.OK, MessageBoxImage.Warning);

    /// <summary>Tests only: answers confirmations automatically.</summary>
    public static bool? AutoAnswer { get; set; }

    public static bool Confirm(string text) =>
        AutoAnswer ?? Show(text, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static MessageBoxResult Show(string text, MessageBoxButton b, MessageBoxImage i, MessageBoxResult def = MessageBoxResult.OK)
    {
        var o = Owner;
        return o != null && o.IsVisible
            ? MessageBox.Show(o, text, Caption, b, i, def, Rtl)
            : MessageBox.Show(text, Caption, b, i, def, Rtl);
    }
}

public static class Text
{
    private static CultureInfo _culture;
    public static CultureInfo Culture => _culture ??= Loc.Culture;

    /// <summary>Makes Arabic search forgiving: أ/إ/آ = ا, ة = ه, ى = ي, removes tashkeel.</summary>
    public static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var ch in s.ToLowerInvariant())
        {
            switch (ch)
            {
                case 'أ': case 'إ': case 'آ': case 'ٱ': sb.Append('ا'); break;
                case 'ة': sb.Append('ه'); break;
                case 'ى': sb.Append('ي'); break;
                case 'ـ': break;
                default:
                    if (ch >= 'ً' && ch <= 'ْ') break; // tashkeel
                    sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }

    public static string Date(DateTime d) => d.ToString("d MMMM yyyy", Culture);

    public static string Size(long bytes) =>
        bytes < 1024 * 1024 ? Loc.F("{0} ك.ب", Math.Max(1, bytes / 1024)) : Loc.F("{0} م.ب", (bytes / 1024.0 / 1024.0).ToString("0.0"));

    public static string Initial(string name) =>
        string.IsNullOrWhiteSpace(name) ? "؟" : name.Trim()[..1];
}

public static class Expiry
{
    public enum State { None, Valid, Soon, Expired }

    public static State Of(DateTime? expiry, int days)
    {
        if (!expiry.HasValue) return State.None;
        var left = (expiry.Value.Date - DateTime.Today).Days;
        if (left < 0) return State.Expired;
        return left <= days ? State.Soon : State.Valid;
    }

    public static string Describe(DateTime? expiry, int days)
    {
        if (!expiry.HasValue) return "";
        var left = (expiry.Value.Date - DateTime.Today).Days;
        return Of(expiry, days) switch
        {
            State.Expired => left == -1 ? Loc.T("انتهى امبارح") : Loc.F("منتهي من {0} يوم", -left),
            State.Soon => left == 0 ? Loc.T("بينتهي النهارده!") : Loc.F("هينتهي خلال {0} يوم ({1})", left, Text.Date(expiry.Value)),
            _ => Loc.F("ساري لحد {0}", Text.Date(expiry.Value)),
        };
    }

    public static Brush BrushFor(State s) => s switch
    {
        State.Expired => (Brush)Application.Current.FindResource("DangerBrush"),
        State.Soon => (Brush)Application.Current.FindResource("WarningBrush"),
        State.Valid => (Brush)Application.Current.FindResource("SuccessBrush"),
        _ => (Brush)Application.Current.FindResource("MutedBrush"),
    };
}

public static class Images
{
    public static ImageSource FromBytes(byte[] bytes, int decodeWidth = 160)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.DecodePixelWidth = decodeWidth;
            bi.StreamSource = new MemoryStream(bytes);
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    public static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic" };

    public static bool IsImage(string path) =>
        Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
}

public static class Files
{
    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أفتح الملف. اتأكد إن عندك برنامج بيفتح النوع ده من الملفات.") + "\n\n" + ex.Message); }
    }

    public static void CopyToClipboard(string path)
    {
        var list = new StringCollection { path };
        System.Windows.Clipboard.SetFileDropList(list);
    }
}

/// <summary>Opens the Windows share window (WhatsApp, Mail, Nearby share, ...).</summary>
public static class ShareHelper
{
    [ComImport, Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDataTransferManagerInterop
    {
        IntPtr GetForWindow([In] IntPtr appWindow, [In] ref Guid riid);
        void ShowShareUIForWindow(IntPtr appWindow);
    }

    private static readonly Guid DtmIid = new(0xa5caee9b, 0x8708, 0x49d1, 0x8d, 0x36, 0x67, 0xd2, 0x5a, 0x8d, 0xa0, 0x0c);
    private static readonly HashSet<IntPtr> Hooked = new();
    private static string _path, _title;

    public static bool Share(Window window, string path, string title)
    {
        try
        {
            _path = path;
            _title = title;
            var hwnd = new WindowInteropHelper(window).Handle;
            var interop = DataTransferManager.As<IDataTransferManagerInterop>();
            if (!Hooked.Contains(hwnd))
            {
                var ptr = interop.GetForWindow(hwnd, DtmIid);
                var dtm = WinRT.MarshalInterface<DataTransferManager>.FromAbi(ptr);
                dtm.DataRequested += OnDataRequested;
                Hooked.Add(hwnd);
            }
            interop.ShowShareUIForWindow(hwnd);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async void OnDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
    {
        var deferral = args.Request.GetDeferral();
        try
        {
            args.Request.Data.Properties.Title = _title ?? Loc.T("مستند");
            args.Request.Data.Properties.Description = Path.GetFileName(_path);
            var file = await StorageFile.GetFileFromPathAsync(_path);
            args.Request.Data.SetStorageItems(new IStorageItem[] { file });
        }
        catch (Exception ex)
        {
            args.Request.FailWithDisplayText(Loc.T("مش قادر أشارك الملف:") + " " + ex.Message);
        }
        finally
        {
            deferral.Complete();
        }
    }
}

public static class StartupReg
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "FamilyDocsReminder";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(Name) != null;
    }

    public static void Set(bool enable)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enable) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --remind");
            else k.DeleteValue(Name, false);
        }
        catch { }
    }
}
