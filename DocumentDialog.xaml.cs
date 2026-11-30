using System.Windows;
using Microsoft.Win32;

namespace FamilyDocs;

public partial class DocumentDialog : Window
{
    private record OwnerItem(string Id, string Name);

    private readonly Doc _doc;
    private readonly bool _isNew;
    private string _filePath;        // a newly chosen file (null = keep existing)
    private string _suggestedTitle;
    private bool _titleTouched;
    private bool _settingTitle;

    public Doc Result => _doc;

    private void SetTitle(string t) { _settingTitle = true; TitleBox.Text = t; _settingTitle = false; }

    /// <param name="existing">Document to edit, or null to add a new one.</param>
    /// <param name="personId">Owner (person/folder) for a new document; null lets the user choose.</param>
    /// <param name="filePath">Pre-selected file (drag &amp; drop or images → PDF).</param>
    public DocumentDialog(Doc existing, string personId, string filePath = null, string suggestedTitle = null)
    {
        InitializeComponent();
        TitleBox.TextChanged += (_, _) => { if (!_settingTitle) _titleTouched = true; };
        _isNew = existing == null;
        _doc = existing ?? new Doc { PersonId = personId };

        Header.Text = _isNew ? Loc.T("إضافة مستند") : Loc.T("تعديل المستند");

        // owners from every section: "مريم — العيلة"
        bool many = Vault.Data.Spaces.Count > 1;
        PersonBox.ItemsSource = Vault.Data.Spaces
            .SelectMany(s => Vault.Data.People.Where(p => p.SpaceId == s.Id)
                .Select(p => new OwnerItem(p.Id, many ? $"{p.Name} — {s.Name}" : p.Name)))
            .ToList();
        PersonBox.SelectionChanged += (_, _) => RefreshTypes();
        PersonBox.SelectedValue = _doc.PersonId;
        RefreshTypes();

        if (!_isNew)
        {
            SetTitle(_doc.Title);
            TypeBox.Text = _doc.Type;
            NotesBox.Text = _doc.Notes;
            FileBox.Text = $"{_doc.OriginalName}  ({Text.Size(_doc.Size)})";
            PickBtn.Content = Loc.T("تغيير الملف...");
            _titleTouched = true;
            if (_doc.Expiry.HasValue)
            {
                HasExpiry.IsChecked = true;
                ExpiryPicker.SelectedDate = _doc.Expiry;
            }
        }
        if (filePath != null) SetFile(filePath, suggestedTitle);

        Loaded += (_, _) =>
        {
            ExpiryPicker.ApplyTemplate();
            if (ExpiryPicker.Template.FindName("PART_TextBox", ExpiryPicker) is System.Windows.Controls.Primitives.DatePickerTextBox tb)
            {
                tb.ApplyTemplate();
                if (tb.Template.FindName("PART_Watermark", tb) is System.Windows.Controls.ContentControl wm)
                    wm.Content = Loc.T("اختار التاريخ من النتيجة");
            }
            if (_isNew && _filePath == null) Pick_Click(null, null);
            TitleBox.Focus();
            TitleBox.SelectAll();
        };
    }

    private Space SelectedSpace()
    {
        var p = Vault.Data.People.FirstOrDefault(x => x.Id == PersonBox.SelectedValue as string);
        return Vault.Data.Spaces.FirstOrDefault(s => s.Id == p?.SpaceId);
    }

    private void RefreshTypes()
    {
        var current = TypeBox.Text;
        TypeBox.ItemsSource = SelectedSpace()?.DocTypes ?? new List<string>();
        TypeBox.Text = current;
    }

    private void SetFile(string path, string suggestedTitle = null)
    {
        _filePath = path;
        var info = new FileInfo(path);
        FileBox.Text = $"{info.Name}  ({Text.Size(info.Length)})";
        _suggestedTitle = suggestedTitle ?? Path.GetFileNameWithoutExtension(path);
        if (!_titleTouched) SetTitle(_suggestedTitle);
    }

    private void Pick_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("اختار المستند"),
            Filter = Loc.T("كل المستندات") + "|*.pdf;*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.doc;*.docx;*.xls;*.xlsx|PDF|*.pdf|" +
                     Loc.T("صور") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.heic|" + Loc.T("كل الملفات") + "|*.*",
        };
        if (dlg.ShowDialog(this) == true) SetFile(dlg.FileName);
    }

    private void Type_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        // if the user has not written a title, use type + owner, e.g. "جواز السفر - مريم"
        if (_titleTouched || TypeBox.SelectedItem is not string type) return;
        var person = Vault.Data.People.FirstOrDefault(x => x.Id == PersonBox.SelectedValue as string);
        SetTitle(person != null ? $"{type} - {person.Name}" : type);
    }

    private void EditTypes_Click(object sender, RoutedEventArgs e)
    {
        var space = SelectedSpace();
        if (space == null) { Msg.Info(Loc.T("اختار الشخص أو الفولدر الأول.")); return; }
        if (!ListEditorWindow.EditDocTypes(this, space)) return;
        var current = TypeBox.Text;
        TypeBox.ItemsSource = null;
        TypeBox.ItemsSource = space.DocTypes;
        TypeBox.Text = current;
    }

    private void Expiry_Toggled(object sender, RoutedEventArgs e)
    {
        ExpiryPicker.IsEnabled = HasExpiry.IsChecked == true;
        if (ExpiryPicker.IsEnabled && ExpiryPicker.SelectedDate == null)
            ExpiryPicker.DisplayDate = DateTime.Today.AddYears(1);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        void Err(string t) { Error.Text = t; Error.Visibility = Visibility.Visible; Anim.Shake(Error); }

        if (_isNew && _filePath == null) { Err(Loc.T("اختار الملف الأول.")); return; }
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) { Err(Loc.T("اكتب اسم للمستند.")); TitleBox.Focus(); return; }
        if (PersonBox.SelectedValue is not string personId) { Err(Loc.T("اختار الشخص أو الفولدر اللي المستند ده بتاعه.")); return; }
        if (HasExpiry.IsChecked == true && ExpiryPicker.SelectedDate == null) { Err(Loc.T("اختار تاريخ الانتهاء أو شيل العلامة.")); return; }

        try
        {
            if (_filePath != null)
            {
                var stored = Vault.StoreFile(_filePath);
                if (!_isNew) Vault.DeleteFile(_doc.StoredFile);
                var info = new FileInfo(_filePath);
                _doc.StoredFile = stored;
                _doc.OriginalName = info.Name;
                _doc.Extension = info.Extension.ToLowerInvariant();
                _doc.Size = info.Length;
            }
        }
        catch (Exception ex) { Err(Loc.T("مش قادر أحفظ الملف:") + " " + ex.Message); return; }

        _doc.Title = TitleBox.Text.Trim();
        _doc.Type = TypeBox.Text?.Trim() ?? "";
        _doc.PersonId = personId;
        _doc.Notes = NotesBox.Text.Trim();
        _doc.Expiry = HasExpiry.IsChecked == true ? ExpiryPicker.SelectedDate?.Date : null;

        var space = SelectedSpace();
        if (space != null && _doc.Type.Length > 0 && !space.DocTypes.Contains(_doc.Type))
            space.DocTypes.Insert(Math.Max(0, space.DocTypes.Count - 1), _doc.Type);

        DialogResult = true;
    }
}
