using System.Windows;
using System.Windows.Media;

namespace FamilyDocs;

/// <summary>Creates a section from a template, or edits a section's name / icon / color.</summary>
public partial class SpaceDialog : Window
{
    public class TemplateView
    {
        public SpaceTemplates.Template T { get; init; }
        public string Name => Loc.T(T.Name);
        public string Description => Loc.T(T.Description);
        public string Icon => T.Icon;
        public Brush ColorBrush => (Brush)new BrushConverter().ConvertFromString(T.Color);
    }

    private readonly Space _existing;
    private bool _nameTouched;

    /// <summary>The new section and its starting folders (when creating).</summary>
    public Space Result { get; private set; }
    public List<Person> NewFolders { get; private set; } = new();

    public SpaceDialog(Space existing = null)
    {
        InitializeComponent();
        _existing = existing;
        Icons.ItemsSource = SpaceTemplates.Icons;
        Colors.ItemsSource = InputDialog.GroupColors;
        NameBox.TextChanged += (_, _) => { if (NameBox.IsKeyboardFocused) _nameTouched = true; };

        if (existing == null)
        {
            Templates.ItemsSource = SpaceTemplates.All.Select(t => new TemplateView { T = t }).ToList();
            // suggest the first template the user does not have yet
            var have = Vault.Data.Spaces.Select(s => s.Name).ToHashSet();
            Templates.SelectedIndex = Math.Max(0, Array.FindIndex(SpaceTemplates.All, t => !have.Contains(Loc.T(t.Name))));
        }
        else
        {
            Header.Text = Loc.T("تعديل القسم");
            TemplatePanel.Visibility = Visibility.Collapsed;
            NameBox.Text = existing.Name;
            Icons.SelectedItem = SpaceTemplates.Icons.Contains(existing.Icon) ? existing.Icon : null;
            Colors.SelectedItem = InputDialog.GroupColors.Contains(existing.Color) ? existing.Color : InputDialog.GroupColors[0];
            _nameTouched = true;
            UpdateKindHint(existing.Kind);
        }
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    private void Template_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (Templates.SelectedItem is not TemplateView tv) return;
        if (!_nameTouched) NameBox.Text = tv.Name;
        Icons.SelectedItem = tv.T.Icon;
        Colors.SelectedItem = InputDialog.GroupColors.Contains(tv.T.Color) ? tv.T.Color : InputDialog.GroupColors[0];
        UpdateKindHint(tv.T.Kind);
    }

    private void UpdateKindHint(string kind) =>
        KindHint.Text = kind == "people"
            ? Loc.T("القسم ده فيه أشخاص (اسم، صلة قرابة، صورة)، ولكل شخص مستنداته.")
            : Loc.T("القسم ده فيه فولدرات، وكل فولدر جواه مستندات. تقدر تضيف فولدرات زي ما إنت عايز.");

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0) { NameBox.Focus(); Anim.Shake(NameBox); return; }
        var icon = Icons.SelectedItem as string ?? "";
        var color = Colors.SelectedItem as string ?? InputDialog.GroupColors[0];

        if (_existing != null)
        {
            _existing.Name = name;
            _existing.Icon = icon;
            _existing.Color = color;
            Result = _existing;
        }
        else
        {
            var t = (Templates.SelectedItem as TemplateView)?.T ?? SpaceTemplates.ByKey("empty");
            var (space, folders) = SpaceTemplates.Create(t, name);
            space.Icon = icon;
            space.Color = color;
            Result = space;
            NewFolders = folders;
        }
        DialogResult = true;
    }
}
