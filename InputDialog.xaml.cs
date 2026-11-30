using System.Windows;

namespace FamilyDocs;

public partial class InputDialog : Window
{
    public static readonly string[] GroupColors =
        { "#0F766E", "#2563EB", "#7C3AED", "#DB2777", "#EA580C", "#CA8A04", "#16A34A", "#475569" };

    public string Value => Input.Text.Trim();
    public string SelectedColor => Colors.SelectedItem as string ?? GroupColors[0];

    public InputDialog(string header, string prompt, string initial = "", bool withColor = false, string color = null)
    {
        InitializeComponent();
        Header.Text = header;
        Prompt.Text = prompt;
        Input.Text = initial ?? "";
        if (withColor)
        {
            ColorPanel.Visibility = Visibility.Visible;
            Colors.ItemsSource = GroupColors;
            Colors.SelectedItem = GroupColors.Contains(color) ? color : GroupColors[0];
        }
        Loaded += (_, _) => { Input.Focus(); Input.SelectAll(); };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (Value.Length == 0) { Input.Focus(); return; }
        DialogResult = true;
    }
}
