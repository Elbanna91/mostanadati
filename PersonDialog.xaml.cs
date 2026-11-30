using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace FamilyDocs;

public partial class PersonDialog : Window
{
    private class GroupChoice
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsChecked { get; set; }
    }

    private readonly Person _person;
    private readonly Space _space;
    private readonly List<GroupChoice> _groups;
    private byte[] _newPhoto;      // new photo picked in this dialog
    private bool _photoRemoved;

    public Person Result => _person;

    public PersonDialog(Person existing, Space space, string preselectGroupId = null)
    {
        InitializeComponent();
        _space = space;
        _person = existing ?? new Person { SpaceId = space.Id };
        if (space.IsPeople)
            Header.Text = existing == null ? Loc.T("إضافة شخص") : Loc.F("تعديل بيانات {0}", existing.Name);
        else
        {
            Header.Text = existing == null ? Loc.T("إضافة فولدر") : Loc.F("تعديل الفولدر {0}", existing.Name);
            RelationLabel.Visibility = RelationRow.Visibility = PhotoBtn.Visibility = Visibility.Collapsed;
            AvatarBorder.CornerRadius = new CornerRadius(18);
        }
        RelationBox.ItemsSource = Vault.Data.Relations;
        NameBox.Text = _person.Name;
        RelationBox.Text = _person.Relation;
        NotesBox.Text = _person.Notes;

        _groups = Vault.Data.Groups.Where(g => g.SpaceId == space.Id).Select(g => new GroupChoice
        {
            Id = g.Id,
            Name = g.Name,
            IsChecked = _person.GroupIds.Contains(g.Id) || (existing == null && g.Id == preselectGroupId),
        }).ToList();
        GroupsList.ItemsSource = _groups;
        NoGroups.Visibility = _groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (!string.IsNullOrEmpty(_person.PhotoFile))
        {
            try { ShowPhoto(Images.FromBytes(Vault.ReadFile(_person.PhotoFile), 200)); } catch { }
        }
        UpdateInitial();
        Loaded += (_, _) => NameBox.Focus();
    }

    private void Name_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateInitial();

    private void UpdateInitial()
    {
        if (InitialText == null) return;
        if (_space is { IsPeople: false })
        {
            InitialText.FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont");
            InitialText.Text = _space.Icon;
        }
        else InitialText.Text = Text.Initial(NameBox.Text);
    }

    private void ShowPhoto(System.Windows.Media.ImageSource src)
    {
        PhotoBrush.ImageSource = src;
        PhotoEllipse.Visibility = src != null ? Visibility.Visible : Visibility.Collapsed;
        RemovePhotoBtn.Visibility = PhotoEllipse.Visibility;
    }

    private void Photo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Loc.T("اختار صورة"), Filter = Loc.T("صور") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            // shrink to a small avatar so data stays light
            var src = PdfMaker.LoadBitmap(dlg.FileName, 300);
            var rot = PdfMaker.ExifRotation(dlg.FileName);
            BitmapSource final = rot == 0 ? src : new TransformedBitmap(src, new System.Windows.Media.RotateTransform(rot));
            var enc = new JpegBitmapEncoder { QualityLevel = 85 };
            enc.Frames.Add(BitmapFrame.Create(final));
            using var ms = new MemoryStream();
            enc.Save(ms);
            _newPhoto = ms.ToArray();
            _photoRemoved = false;
            ShowPhoto(Images.FromBytes(_newPhoto, 200));
        }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أفتح الصورة دي:") + " " + ex.Message); }
    }

    private void RemovePhoto_Click(object sender, RoutedEventArgs e)
    {
        _newPhoto = null;
        _photoRemoved = true;
        ShowPhoto(null);
    }

    private void EditRelations_Click(object sender, RoutedEventArgs e)
    {
        var current = RelationBox.Text;
        if (!ListEditorWindow.EditRelations(this)) return;
        RelationBox.ItemsSource = null;
        RelationBox.ItemsSource = Vault.Data.Relations;
        RelationBox.Text = current;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text)) { NameBox.Focus(); return; }
        _person.Name = NameBox.Text.Trim();
        _person.Relation = RelationBox.Text?.Trim() ?? "";
        if (_space.IsPeople && _person.Relation.Length > 0 && !Vault.Data.Relations.Contains(_person.Relation))
            Vault.Data.Relations.Add(_person.Relation);
        _person.Notes = NotesBox.Text.Trim();
        _person.GroupIds = _groups.Where(g => g.IsChecked).Select(g => g.Id).ToList();

        if (_newPhoto != null || _photoRemoved)
        {
            Vault.DeleteFile(_person.PhotoFile);
            _person.PhotoFile = _newPhoto != null ? Vault.StoreBytes(_newPhoto) : null;
        }
        DialogResult = true;
    }
}
