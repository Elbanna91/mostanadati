using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace FamilyDocs;

public partial class ImagesPdfDialog : Window
{
    public class ImgItem : INotifyPropertyChanged
    {
        private int _rotation, _number;
        public string Path { get; set; }
        public string Name => System.IO.Path.GetFileName(Path);
        public ImageSource Thumb { get; set; }
        public int Rotation { get => _rotation; set { _rotation = value; Notify(nameof(Rotation)); } }
        public int Number { get => _number; set { _number = value; Notify(nameof(Number)); } }
        public event PropertyChangedEventHandler PropertyChanged;
        private void Notify(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    private readonly ObservableCollection<ImgItem> _items = new();

    /// <summary>Path of the generated PDF (in the temp folder).</summary>
    public string PdfPath { get; private set; }

    public ImagesPdfDialog(IEnumerable<string> initial = null)
    {
        InitializeComponent();
        List.ItemsSource = _items;
        _items.CollectionChanged += (_, _) => Renumber();
        if (initial != null) AddFiles(initial);
        Renumber();
    }

    private void Renumber()
    {
        for (int i = 0; i < _items.Count; i++) _items[i].Number = i + 1;
        Empty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OkBtn.IsEnabled = _items.Count > 0;
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        var bad = new List<string>();
        foreach (var p in paths.Where(Images.IsImage))
        {
            try
            {
                _items.Add(new ImgItem
                {
                    Path = p,
                    Thumb = PdfMaker.LoadBitmap(p, 140),
                    Rotation = PdfMaker.ExifRotation(p),
                });
            }
            catch { bad.Add(System.IO.Path.GetFileName(p)); }
        }
        if (bad.Count > 0) Msg.Error(Loc.T("الصور دي مش قادر أفتحها:") + "\n" + string.Join("\n", bad));
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("اختار الصور (ممكن أكتر من صورة)"),
            Filter = Loc.T("صور") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic",
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) == true) AddFiles(dlg.FileNames);
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }

    private static ImgItem ItemOf(object sender) => (ImgItem)((FrameworkElement)sender).DataContext;

    private void Up_Click(object sender, RoutedEventArgs e)
    {
        var i = _items.IndexOf(ItemOf(sender));
        if (i > 0) _items.Move(i, i - 1);
    }

    private void Down_Click(object sender, RoutedEventArgs e)
    {
        var i = _items.IndexOf(ItemOf(sender));
        if (i >= 0 && i < _items.Count - 1) _items.Move(i, i + 1);
    }

    private void Rotate_Click(object sender, RoutedEventArgs e)
    {
        var it = ItemOf(sender);
        it.Rotation = (it.Rotation + 90) % 360;
    }

    private void Remove_Click(object sender, RoutedEventArgs e) => _items.Remove(ItemOf(sender));

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Cursor = System.Windows.Input.Cursors.Wait;
            var bytes = PdfMaker.FromImages(_items.Select(i => (i.Path, i.Rotation)).ToList());
            var dir = System.IO.Path.Combine(Paths.Temp, "pdf-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            PdfPath = System.IO.Path.Combine(dir, Loc.T("مستند") + ".pdf");
            File.WriteAllBytes(PdfPath, bytes);
            DialogResult = true;
        }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أعمل الـ PDF:") + " " + ex.Message); }
        finally { Cursor = null; }
    }
}
