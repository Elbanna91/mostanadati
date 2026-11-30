using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

namespace FamilyDocs;

/// <summary>Edits a dropdown list (document types / relations): add, rename, delete, reorder, reset.</summary>
public partial class ListEditorWindow : Window
{
    private readonly ObservableCollection<string> _items;
    private readonly List<string> _target;
    private readonly string[] _defaults;
    private readonly Dictionary<string, string> _renames = new(); // original -> new name

    /// <summary>Old → new names the user renamed (to update existing records).</summary>
    public IReadOnlyDictionary<string, string> Renames => _renames;

    public ListEditorWindow(string header, string hint, List<string> target, string[] defaults)
    {
        InitializeComponent();
        Header.Text = header;
        HintText.Text = hint;
        _target = target;
        _defaults = defaults;
        _items = new ObservableCollection<string>(target);
        List.ItemsSource = _items;
        Loaded += (_, _) => NewItem.Focus();
    }

    /// <summary>Opens the editor for document types and applies the result (renames also update saved documents).</summary>
    public static bool EditDocTypes(Window owner, Space space)
    {
        if (space == null) return false;
        // "reset" goes back to the template of a matching section, or to the general list
        var template = SpaceTemplates.All.FirstOrDefault(t => Loc.T(t.Name) == space.Name)
                       ?? SpaceTemplates.All.First(t => t.Kind == space.Kind);
        var w = new ListEditorWindow(Loc.F("أنواع المستندات — {0}", space.Name),
            Loc.T("الأنواع اللي بتظهر لما تضيف مستند. لو غيّرت اسم نوع، كل المستندات اللي من النوع ده هتتغير معاه. ولو مسحت نوع، المستندات بتفضل زي ما هي."),
            space.DocTypes, template.Types.Select(Loc.T).ToArray()) { Owner = owner };
        if (w.ShowDialog() != true) return false;
        var people = Vault.Data.People.Where(p => p.SpaceId == space.Id).Select(p => p.Id).ToHashSet();
        foreach (var d in Vault.Data.Docs.Where(d => people.Contains(d.PersonId)))
            if (w.Renames.TryGetValue(d.Type ?? "", out var n)) d.Type = n;
        Vault.Save();
        return true;
    }

    public static bool EditRelations(Window owner)
    {
        var w = new ListEditorWindow(Loc.T("قائمة صلة القرابة"),
            Loc.T("الاختيارات اللي بتظهر في \"صلة القرابة\" لما تضيف شخص. لو غيّرت اسم، الأشخاص اللي متسجلين بيه هيتغيروا معاه."),
            Vault.Data.Relations, SpaceTemplates.DefaultRelations.Select(Loc.T).ToArray()) { Owner = owner };
        if (w.ShowDialog() != true) return false;
        foreach (var p in Vault.Data.People)
            if (w.Renames.TryGetValue(p.Relation ?? "", out var n)) p.Relation = n;
        Vault.Save();
        return true;
    }

    private static string ItemOf(object sender) => (string)((FrameworkElement)sender).DataContext;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var t = NewItem.Text.Trim();
        if (t.Length == 0) return;
        if (_items.Contains(t)) { Msg.Info(Loc.T("العنصر ده موجود في القائمة بالفعل.")); return; }
        _items.Add(t);
        List.ScrollIntoView(t);
        NewItem.Clear();
        NewItem.Focus();
    }

    private void NewItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Add_Click(sender, e); e.Handled = true; }
    }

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

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        var old = ItemOf(sender);
        var dlg = new InputDialog(Loc.T("تعديل"), Loc.T("الاسم الجديد"), old) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Value == old) return;
        if (_items.Contains(dlg.Value)) { Msg.Info(Loc.T("الاسم ده موجود في القائمة بالفعل.")); return; }
        _items[_items.IndexOf(old)] = dlg.Value;

        // remember the rename against the ORIGINAL name (handles renaming twice)
        var original = _renames.FirstOrDefault(kv => kv.Value == old).Key ?? old;
        _renames[original] = dlg.Value;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var item = ItemOf(sender);
        _items.Remove(item);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!Msg.Confirm(Loc.T("ترجّع القائمة زي ما كانت أول ما سطّبت البرنامج؟") + "\n" + Loc.T("أي حاجة إنت ضفتها للقائمة هتتشال منها (البيانات المحفوظة مش هتتأثر)."))) return;
        _items.Clear();
        foreach (var d in _defaults) _items.Add(d);
        _renames.Clear();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (NewItem.Text.Trim().Length > 0) Add_Click(sender, e); // don't lose a typed item
        _target.Clear();
        _target.AddRange(_items);
        DialogResult = true;
    }
}
