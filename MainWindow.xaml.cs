using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace FamilyDocs;

// ---------- small view models used by the lists ----------

public static class Brushes2
{
    private static readonly BrushConverter Conv = new();
    public static Brush Of(string hex) => (Brush)Conv.ConvertFromString(hex);
}

public class SpaceView
{
    public Space Space { get; init; }
    public string Name => Space.Name;
    public string Icon => Space.Icon;
    public Brush ColorBrush => Brushes2.Of(Space.Color);
    public int Count { get; init; }
}

public class SpaceTileView
{
    public Space Space { get; init; }
    public bool IsAdd => Space == null;
    public bool IsReal => Space != null;
    public string Name => Space?.Name;
    public string Icon => Space?.Icon;
    public Brush ColorBrush => Space == null ? Brushes.Transparent : Brushes2.Of(Space.Color);
    public string Summary { get; init; }
    public bool HasWarning { get; init; }
    public Brush WarnBrush { get; init; }
}

public class GroupView
{
    public Group Group { get; init; }
    public string Name { get; init; }
    public int Count { get; init; }
    public Brush ColorBrush { get; init; }
    public bool IsRealGroup => Group != null;
}

public class PersonView
{
    private static readonly string[] Palette =
        { "#0F766E", "#2563EB", "#7C3AED", "#DB2777", "#EA580C", "#0891B2", "#65A30D", "#9333EA" };

    public Person Person { get; init; }
    public Space Space { get; init; }
    public string Name => Person.Name;
    public string Initial => Space.IsPeople ? Text.Initial(Person.Name) : Space.Icon;
    public FontFamily InitialFont => Space.IsPeople ? new FontFamily("Segoe UI") : (FontFamily)Application.Current.FindResource("IconFont");
    public CornerRadius AvatarRadius => Space.IsPeople ? new CornerRadius(22) : new CornerRadius(11);
    public string Subtitle { get; init; }
    public ImageSource Photo { get; init; }
    public bool HasPhoto => Photo != null;
    public bool HasWarning { get; init; }
    public Brush WarnBrush { get; init; }
    public Brush AvatarBrush => Space.IsPeople ? ColorFor(Person.Id) : Brushes2.Of(Space.Color);

    public static Brush ColorFor(string id) => Brushes2.Of(Palette[Math.Abs(StableHash(id) % Palette.Length)]);
    private static int StableHash(string s) { int h = 17; foreach (var c in s) h = h * 31 + c; return h == int.MinValue ? 0 : h; }
}

public class DocView
{
    public Doc Doc { get; init; }
    public string Title => Doc.Title;
    public string Type => Doc.Type;
    public bool HasType => !string.IsNullOrEmpty(Doc.Type);
    public string Owner { get; init; }          // "مريم • العيلة"
    public bool ShowPerson { get; init; }
    public string ExtLabel => string.IsNullOrEmpty(Doc.Extension) ? "FILE" : Doc.Extension.TrimStart('.').ToUpperInvariant();
    public Brush ExtBrush => Brushes2.Of(Doc.Extension switch
    {
        ".pdf" => "#DC2626",
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif" or ".webp" or ".heic" or ".tif" or ".tiff" => "#2563EB",
        ".doc" or ".docx" => "#1D4ED8",
        ".xls" or ".xlsx" => "#15803D",
        _ => "#64748B",
    });
    public string Meta => Loc.F("{0} • اتضاف {1}", Text.Size(Doc.Size), Text.Date(Doc.AddedAt));
    public bool HasExpiry => Doc.Expiry.HasValue;
    public string ExpiryText { get; init; }
    public Brush ExpiryBrush { get; init; }
    public bool HasNotes => !string.IsNullOrWhiteSpace(Doc.Notes);
    // compact rows on the home screen
    public string SideText { get; init; }
    public Brush SideBrush { get; init; }
}

public partial class MainWindow : Window
{
    private enum Mode { Home, Space, Person, Search, Reminders }

    private Mode _mode = Mode.Home;
    private string _spaceId;
    private string _groupId;          // null = everyone in the section
    private Person _person;
    private bool _refreshing;
    private static string AllTypes => Loc.T("كل الأنواع");

    // undo
    private VaultData _undoSnapshot;
    private string _undoPersonId, _undoSpaceId;
    private Mode _undoMode;
    private readonly List<string> _pendingFiles = new();
    private readonly System.Windows.Threading.DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(8) };

    // animation bookkeeping
    private string _lastContextKey;
    private DateTime _animDocsUntil, _animPeopleUntil;
    private int _lastReminderCount = -1;

    private static VaultData D => Vault.Data;
    private Space CurrentSpace => D.Spaces.FirstOrDefault(s => s.Id == _spaceId);

    public MainWindow()
    {
        InitializeComponent();
        LockBtn.Visibility = Vault.IsEncrypted ? Visibility.Visible : Visibility.Collapsed;
        _animPeopleUntil = _animDocsUntil = DateTime.Now.AddSeconds(1.2);
        RefreshAll();
        Anim.Float(EmptyIcon);
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); CommitPending(); Anim.ToastHide(Toast); };
        Dispatcher.ShutdownStarted += (_, _) => CommitPending();
        Closing += (_, _) => CommitPending();
        Loaded += async (_, _) =>
        {
            await Task.Delay(400);
            await AutoBackupIfDue();
        };
    }

    // =====================================================================
    // Refresh
    // =====================================================================

    private void RefreshAll()
    {
        RefreshSidebar();
        RefreshMiddle();
        RefreshContent();
        RefreshReminders();
    }

    private string SpaceOf(string personId) => D.People.FirstOrDefault(p => p.Id == personId)?.SpaceId;

    private void RefreshSidebar()
    {
        _refreshing = true;
        var views = D.Spaces.Select(s =>
        {
            var people = D.People.Where(p => p.SpaceId == s.Id).Select(p => p.Id).ToHashSet();
            return new SpaceView { Space = s, Count = D.Docs.Count(d => people.Contains(d.PersonId)) };
        }).ToList();
        SpacesList.ItemsSource = views;
        SpacesList.SelectedItem = _mode is Mode.Space or Mode.Person ? views.FirstOrDefault(v => v.Space.Id == _spaceId) : null;

        var sel = (Brush)FindResource("SidebarSelBrush");
        HomeBtn.Background = _mode == Mode.Home ? sel : Brushes.Transparent;
        RemindersBtn.Background = _mode == Mode.Reminders ? sel : Brushes.Transparent;
        _refreshing = false;
    }

    private void RefreshMiddle()
    {
        var space = CurrentSpace;
        bool show = space != null && _mode is Mode.Space or Mode.Person;
        MiddleCol.Width = new GridLength(show ? 290 : 0);
        MiddlePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        _refreshing = true;
        SpaceIconBox.Background = Brushes2.Of(space.Color);
        SpaceIcon.Text = space.Icon;
        AddPersonText.Text = space.IsPeople ? Loc.T("إضافة شخص") : Loc.T("إضافة فولدر");
        AddPersonIcon.Text = space.IsPeople ? "" : "";
        GroupsLabel.Text = space.IsPeople ? Loc.T("الجروبات") : Loc.T("التصنيفات");

        // groups (chips)
        var groups = D.Groups.Where(g => g.SpaceId == space.Id).ToList();
        if (_groupId != null && groups.All(g => g.Id != _groupId)) _groupId = null;
        var spacePeople = D.People.Where(p => p.SpaceId == space.Id).ToList();
        var chips = new List<GroupView> { new() { Group = null, Name = Loc.T("الكل"), Count = spacePeople.Count, ColorBrush = Brushes2.Of("#94A3B8") } };
        chips.AddRange(groups.Select(g => new GroupView
        {
            Group = g, Name = g.Name, ColorBrush = Brushes2.Of(g.Color),
            Count = spacePeople.Count(p => p.GroupIds.Contains(g.Id)),
        }));
        GroupChips.ItemsSource = chips;
        GroupChips.SelectedItem = chips.FirstOrDefault(c => c.Group?.Id == _groupId) ?? chips[0];
        GroupChips.Visibility = groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var group = groups.FirstOrDefault(g => g.Id == _groupId);
        PeopleTitle.Text = group != null ? $"{space.Name} • {group.Name}" : space.Name;

        var people = spacePeople.Where(p => _groupId == null || p.GroupIds.Contains(_groupId)).ToList();
        PeopleSubtitle.Text = space.IsPeople
            ? (people.Count == 1 ? Loc.T("شخص واحد") : Loc.F("{0} أشخاص", people.Count))
            : (people.Count == 1 ? Loc.T("فولدر واحد") : Loc.F("{0} فولدرات", people.Count));

        int days = D.Settings.ReminderDays;
        var views = people.Select(p =>
        {
            var docs = D.Docs.Where(d => d.PersonId == p.Id).ToList();
            var worst = Worst(docs.Select(d => d.Expiry), days);
            var count = docs.Count == 0 ? Loc.T("مفيش مستندات") : docs.Count == 1 ? Loc.T("مستند واحد") : Loc.F("{0} مستندات", docs.Count);
            return new PersonView
            {
                Person = p,
                Space = space,
                Subtitle = string.IsNullOrEmpty(p.Relation) || !space.IsPeople ? count : $"{p.Relation} • {count}",
                Photo = space.IsPeople ? LoadPhoto(p, 96) : null,
                HasWarning = worst != Expiry.State.None,
                WarnBrush = Expiry.BrushFor(worst),
            };
        }).ToList();
        PeopleList.ItemsSource = views;
        PeopleList.SelectedItem = _mode == Mode.Person ? views.FirstOrDefault(v => v.Person == _person) : null;

        NoPeople.Visibility = views.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoPeopleIcon.Text = space.IsPeople ? "" : "";
        NoPeopleText.Text = spacePeople.Count > 0
            ? Loc.T("مفيش حاجة في الجروب ده لسه.")
            : space.IsPeople
                ? Loc.T("ابدأ بإضافة نفسك وأفراد عيلتك من زرار \"إضافة شخص\"")
                : Loc.T("ضيف فولدر عشان ترتّب فيه مستنداتك، مثلاً \"شهادات\" أو \"عقود\".");
        _refreshing = false;
    }

    private static Expiry.State Worst(IEnumerable<DateTime?> expiries, int days)
    {
        var states = expiries.Select(e => Expiry.Of(e, days)).ToList();
        return states.Contains(Expiry.State.Expired) ? Expiry.State.Expired
             : states.Contains(Expiry.State.Soon) ? Expiry.State.Soon : Expiry.State.None;
    }

    private void RefreshContent()
    {
        PersonHeader.Visibility = PersonToolbar.Visibility = SimpleHeader.Visibility = Visibility.Collapsed;
        bool home = _mode == Mode.Home;
        HomePanel.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        DocsArea.Visibility = HeaderArea.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        int days = D.Settings.ReminderDays;
        List<Doc> docs;

        switch (_mode)
        {
            case Mode.Home:
                RefreshHome();
                break;

            case Mode.Person when _person != null && D.People.Contains(_person):
                ShowPersonHeader();
                PersonToolbar.Visibility = Visibility.Visible;
                docs = D.Docs.Where(d => d.PersonId == _person.Id).ToList();
                RefreshTypeFilter(docs);
                if (TypeFilter.SelectedItem is string t && t != AllTypes) docs = docs.Where(d => d.Type == t).ToList();
                var types = CurrentSpace?.DocTypes ?? new List<string>();
                docs = docs.OrderBy(d => types.IndexOf(d.Type) is var i && i < 0 ? 999 : i).ThenBy(d => d.Title).ToList();
                SetDocs(docs, showPerson: false);
                SetEmpty(docs.Count == 0, "", Loc.F("مفيش مستندات في \"{0}\" لسه", _person.Name),
                    Loc.T("اضغط \"إضافة مستند\"، أو اسحب الملفات من الجهاز وارميها هنا.") + "\n" +
                    Loc.T("لو عندك صور (زي وش وضهر البطاقة) استخدم \"صور ← PDF\"."));
                break;

            case Mode.Search:
                SimpleHeader.Visibility = Visibility.Visible;
                var q = Text.Normalize(SearchBox.Text.Trim());
                var personMatch = D.People.Where(p => Text.Normalize(p.Name).Contains(q) || Text.Normalize(p.Relation).Contains(q))
                                          .Select(p => p.Id).ToHashSet();
                var spaceMatch = D.Spaces.Where(s => Text.Normalize(s.Name).Contains(q)).Select(s => s.Id).ToHashSet();
                docs = D.Docs.Where(d => personMatch.Contains(d.PersonId)
                                         || spaceMatch.Contains(SpaceOf(d.PersonId) ?? "")
                                         || Text.Normalize(d.Title).Contains(q)
                                         || Text.Normalize(d.Type).Contains(q)
                                         || Text.Normalize(d.Notes).Contains(q)
                                         || Text.Normalize(d.OriginalName).Contains(q))
                             .OrderBy(d => d.Title).ToList();
                SHTitle.Text = Loc.F("نتايج البحث عن \"{0}\"", SearchBox.Text.Trim());
                SHSubtitle.Text = docs.Count == 0 ? "" : Loc.F("لقيت {0} مستند", docs.Count);
                SetDocs(docs, showPerson: true);
                SetEmpty(docs.Count == 0, "", Loc.T("ملقيتش حاجة"), Loc.T("جرّب كلمة تانية، زي اسم الشخص أو \"باسبور\" أو \"بطاقة\"."));
                break;

            case Mode.Reminders:
                SimpleHeader.Visibility = Visibility.Visible;
                docs = D.Docs.Where(d => Expiry.Of(d.Expiry, days) is Expiry.State.Expired or Expiry.State.Soon)
                             .OrderBy(d => d.Expiry).ToList();
                SHTitle.Text = Loc.T("تنبيهات الصلاحية");
                SHSubtitle.Text = Loc.F("المستندات المنتهية أو اللي هتنتهي خلال {0} يوم. (تقدر تغيّر المدة من الإعدادات)", days);
                SetDocs(docs, showPerson: true);
                SetEmpty(docs.Count == 0, "", Loc.T("كله تمام 👌"), Loc.T("مفيش أي مستند منتهي أو قرب ينتهي."));
                break;

            default: // a section is open but nobody selected
                _mode = CurrentSpace != null ? Mode.Space : Mode.Home;
                if (_mode == Mode.Home) { RefreshContent(); return; }
                SetDocs(new List<Doc>(), false);
                var sp = CurrentSpace;
                bool empty = !D.People.Any(p => p.SpaceId == sp.Id);
                if (sp.IsPeople)
                    SetEmpty(true, "", empty ? Loc.T("ابدأ بإضافة الأشخاص") : Loc.T("اختار شخص"),
                        empty ? Loc.T("ضيف نفسك وأفراد عيلتك من زرار \"إضافة شخص\"، وبعدين ضيف لكل واحد مستنداته.")
                              : Loc.T("اختار شخص من القائمة عشان تشوف مستنداته."));
                else
                    SetEmpty(true, "", empty ? Loc.T("ابدأ بإضافة فولدر") : Loc.T("اختار فولدر"),
                        empty ? Loc.T("ضيف فولدر من زرار \"إضافة فولدر\"، وبعدين ضيف جواه المستندات.")
                              : Loc.T("اختار فولدر من القائمة عشان تشوف مستنداته."));
                break;
        }
        AnimateContextChange();
    }

    // ---------- home ----------

    private void RefreshHome()
    {
        int days = D.Settings.ReminderDays;
        var now = DateTime.Now;
        HomeGreeting.Text = now.Hour < 12 ? Loc.T("صباح الخير 👋") : Loc.T("مساء الخير 👋");
        HomeDate.Text = now.ToString(Loc.IsEnglish ? "dddd, d MMMM yyyy" : "dddd، d MMMM yyyy", Text.Culture);

        StatDocs.Text = D.Docs.Count.ToString(Text.Culture);
        StatSpaces.Text = D.Spaces.Count.ToString(Text.Culture);
        int people = D.People.Count(p => D.Spaces.FirstOrDefault(s => s.Id == p.SpaceId)?.IsPeople == true);
        int folders = D.People.Count - people;
        StatSpacesSub.Text = Loc.F("أقسام • {0} شخص • {1} فولدر", people, folders);

        int alerts = D.Docs.Count(d => Expiry.Of(d.Expiry, days) is Expiry.State.Expired or Expiry.State.Soon);
        StatAlerts.Text = alerts.ToString(Text.Culture);
        StatAlerts.Foreground = (Brush)FindResource(alerts > 0 ? "WarningBrush" : "SuccessBrush");
        StatAlertsSub.Text = alerts > 0 ? Loc.T("محتاجين تجديد") : Loc.T("كله تمام");

        var last = D.Settings.LastBackup;
        StatBackup.Text = last.HasValue ? Text.Date(last.Value) : Loc.T("لسه");
        bool backupOld = !last.HasValue || (now - last.Value).TotalDays > 14;
        StatBackup.Foreground = (Brush)FindResource(backupOld ? "WarningBrush" : "TextBrush");
        StatBackupSub.Text = string.IsNullOrEmpty(D.Settings.BackupFolder) ? Loc.T("آخر نسخة احتياطية • اضغط عشان تجهّزها") : Loc.T("آخر نسخة احتياطية");

        // section tiles (+ "new section")
        var tiles = D.Spaces.Select(s =>
        {
            var ids = D.People.Where(p => p.SpaceId == s.Id).Select(p => p.Id).ToHashSet();
            var docs = D.Docs.Where(d => ids.Contains(d.PersonId)).ToList();
            var worst = Worst(docs.Select(d => d.Expiry), days);
            var items = s.IsPeople ? Loc.F("{0} شخص", ids.Count) : Loc.F("{0} فولدر", ids.Count);
            return new SpaceTileView
            {
                Space = s,
                Summary = Loc.F("{0} مستند • {1}", docs.Count, items),
                HasWarning = worst != Expiry.State.None,
                WarnBrush = Expiry.BrushFor(worst),
            };
        }).ToList();
        tiles.Add(new SpaceTileView());
        SpaceTiles.ItemsSource = tiles;

        // expiring soon (top 4) and recently added (top 5)
        var expiring = D.Docs.Where(d => Expiry.Of(d.Expiry, days) is Expiry.State.Expired or Expiry.State.Soon)
                             .OrderBy(d => d.Expiry).Take(4)
                             .Select(d => Compact(d, Expiry.Describe(d.Expiry, days), Expiry.BrushFor(Expiry.Of(d.Expiry, days)))).ToList();
        ExpiringList.ItemsSource = expiring;
        NoExpiring.Visibility = expiring.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var recent = D.Docs.OrderByDescending(d => d.AddedAt).Take(5)
                           .Select(d => Compact(d, Text.Date(d.AddedAt), (Brush)FindResource("MutedBrush"))).ToList();
        RecentList.ItemsSource = recent;
        NoRecent.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private DocView Compact(Doc d, string side, Brush sideBrush) => new()
    {
        Doc = d, Owner = OwnerText(d), ShowPerson = true, SideText = side, SideBrush = sideBrush,
    };

    private string OwnerText(Doc d)
    {
        var p = D.People.FirstOrDefault(x => x.Id == d.PersonId);
        var s = D.Spaces.FirstOrDefault(x => x.Id == p?.SpaceId);
        return p == null ? "" : s == null ? p.Name : $"{p.Name} • {s.Name}";
    }

    // ---------- animations ----------

    /// <summary>Animates the content area only when the user moved to something new (not after a simple edit).</summary>
    private void AnimateContextChange()
    {
        var key = $"{_mode}|{_spaceId}|{_person?.Id}|{SearchBox.Text.Trim()}";
        if (key == _lastContextKey) return;
        _lastContextKey = key;
        _animDocsUntil = DateTime.Now.AddMilliseconds(900);
        if (_mode == Mode.Home) { Anim.Enter(HomeGreeting, 0, 10, 350); Anim.Enter(HomeDate, 60, 10, 350); return; }
        Anim.SlideIn(HeaderArea, Loc.IsEnglish ? 24 : -24);
        Anim.SlideIn(PersonToolbar, Loc.IsEnglish ? 16 : -16);
        if (EmptyState.Visibility == Visibility.Visible) Anim.Enter(EmptyState, 60, 16, 380);
    }

    /// <summary>List items fade in one after another.</summary>
    private void AnimatedItem_Loaded(object sender, RoutedEventArgs e)
    {
        var fe = (FrameworkElement)sender;
        int idx = -1;
        if (DateTime.Now < _animDocsUntil)
        {
            if (fe.DataContext is DocView dv)
                idx = Math.Max(DocsList.Items.IndexOf(dv), Math.Max(ExpiringList.Items.IndexOf(dv), RecentList.Items.IndexOf(dv)));
            else if (fe.DataContext is SpaceTileView tv) idx = SpaceTiles.Items.IndexOf(tv);
        }
        if (fe.DataContext is PersonView pv && DateTime.Now < _animPeopleUntil) idx = PeopleList.Items.IndexOf(pv);
        if (idx < 0) return;
        Anim.Enter(fe, Math.Clamp(idx, 0, 12) * 45);
    }

    private void AnimatedStat_Loaded(object sender, RoutedEventArgs e)
    {
        var fe = (FrameworkElement)sender;
        Anim.Enter(fe, int.Parse((string)fe.Tag) * 70 + 80, 14, 360);
    }

    // ---------- document list ----------

    private void SetDocs(List<Doc> docs, bool showPerson)
    {
        int days = D.Settings.ReminderDays;
        DocsList.ItemsSource = docs.Select(d =>
        {
            var state = Expiry.Of(d.Expiry, days);
            return new DocView
            {
                Doc = d,
                Owner = OwnerText(d),
                ShowPerson = showPerson,
                ExpiryText = Expiry.Describe(d.Expiry, days),
                ExpiryBrush = Expiry.BrushFor(state),
            };
        }).ToList();
    }

    private void SetEmpty(bool show, string icon, string title, string text)
    {
        EmptyState.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DocsList.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        EmptyIcon.Text = icon;
        EmptyTitle.Text = title;
        EmptyText.Text = text;
    }

    private void ShowPersonHeader()
    {
        var space = CurrentSpace;
        PersonHeader.Visibility = Visibility.Visible;
        PHName.Text = _person.Name;
        bool people = space?.IsPeople != false;
        PHAvatar.CornerRadius = new CornerRadius(people ? 32 : 16);
        PHAvatar.Background = people ? PersonView.ColorFor(_person.Id) : Brushes2.Of(space.Color);
        PHInitial.FontFamily = people ? new FontFamily("Segoe UI") : (FontFamily)FindResource("IconFont");
        PHInitial.Text = people ? Text.Initial(_person.Name) : space.Icon;
        var photo = people ? LoadPhoto(_person, 160) : null;
        PHPhotoBrush.ImageSource = photo;
        PHPhoto.Visibility = photo != null ? Visibility.Visible : Visibility.Collapsed;

        PHChips.Children.Clear();
        if (space != null) PHChips.Children.Add(Chip(space.Name, "#FFFFFF", space.Color, space.Color));
        if (people && !string.IsNullOrEmpty(_person.Relation)) PHChips.Children.Add(Chip(_person.Relation, "#F1F5F9", "#334155"));
        foreach (var g in D.Groups.Where(g => _person.GroupIds.Contains(g.Id)))
            PHChips.Children.Add(Chip(g.Name, "#FFFFFF", g.Color, g.Color));
        if (!string.IsNullOrWhiteSpace(_person.Notes))
            PHChips.Children.Add(new TextBlock { Text = _person.Notes, Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
    }

    private static Border Chip(string text, string bg, string fg, string border = null) => new()
    {
        Background = Brushes2.Of(bg),
        BorderBrush = border != null ? Brushes2.Of(border) : null,
        BorderThickness = new Thickness(border != null ? 1 : 0),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(8, 2, 8, 2),
        Margin = new Thickness(0, 0, 6, 0),
        Child = new TextBlock { Text = text, FontSize = 12.5, Foreground = Brushes2.Of(fg) },
    };

    private void RefreshTypeFilter(List<Doc> personDocs)
    {
        var selected = TypeFilter.SelectedItem as string;
        var types = personDocs.Select(d => d.Type).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList();
        var items = new List<string> { AllTypes };
        items.AddRange(types);
        _refreshing = true;
        TypeFilter.ItemsSource = items;
        TypeFilter.SelectedItem = selected != null && items.Contains(selected) ? selected : AllTypes;
        TypeFilter.Visibility = types.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _refreshing = false;
    }

    private void RefreshReminders()
    {
        int days = D.Settings.ReminderDays;
        int expired = D.Docs.Count(d => Expiry.Of(d.Expiry, days) == Expiry.State.Expired);
        int soon = D.Docs.Count(d => Expiry.Of(d.Expiry, days) == Expiry.State.Soon);
        int total = expired + soon;
        RemindersBadge.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
        RemindersCount.Text = total.ToString(Text.Culture);
        if (total > 0 && total != _lastReminderCount) Anim.Pulse(RemindersBadge);
        _lastReminderCount = total;

        var showBanner = total > 0 && _mode is Mode.Space or Mode.Person or Mode.Search;
        if (showBanner && Banner.Visibility != Visibility.Visible) Anim.Enter(Banner, 150, -10, 350);
        Banner.Visibility = showBanner ? Visibility.Visible : Visibility.Collapsed;
        var parts = new List<string>();
        if (expired > 0) parts.Add(expired == 1 ? Loc.T("مستند منتهي") : Loc.F("{0} مستندات منتهية", expired));
        if (soon > 0) parts.Add(soon == 1 ? Loc.T("مستند قرب ينتهي") : Loc.F("{0} مستندات قربت تنتهي", soon));
        BannerText.Text = Loc.F("عندك {0} — محتاجين تجديد.", string.Join(Loc.T(" و"), parts));
    }

    private static ImageSource LoadPhoto(Person p, int width)
    {
        if (string.IsNullOrEmpty(p.PhotoFile)) return null;
        try { return Images.FromBytes(Vault.ReadFile(p.PhotoFile), width); } catch { return null; }
    }

    private void SaveAndRefresh(bool keepUndo = false)
    {
        if (!keepUndo && _undoSnapshot != null)
        {
            // any other change ends the undo window, so undo never reverts newer edits
            _toastTimer.Stop();
            CommitPending();
            Anim.ToastHide(Toast);
        }
        try { Vault.Save(); }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أحفظ التغييرات:") + " " + ex.Message); }
        RefreshAll();
    }

    // =====================================================================
    // Navigation
    // =====================================================================

    private void ClearSearch()
    {
        if (SearchBox.Text.Length == 0) return;
        _refreshing = true;
        SearchBox.Text = "";
        _refreshing = false;
    }

    internal void Home_Click(object sender, RoutedEventArgs e)
    {
        ClearSearch();
        _mode = Mode.Home;
        _person = null;
        RefreshAll();
    }

    internal void OpenSpace(Space s)
    {
        if (s == null) return;
        ClearSearch();
        if (_spaceId != s.Id) { _groupId = null; _person = null; }
        _spaceId = s.Id;
        _mode = _person != null && _person.SpaceId == s.Id ? Mode.Person : Mode.Space;
        _animPeopleUntil = DateTime.Now.AddMilliseconds(900);
        RefreshAll();
    }

    private void OpenPerson(Person p)
    {
        if (p == null) return;
        ClearSearch();
        _spaceId = p.SpaceId;
        _person = p;
        _mode = Mode.Person;
        _groupId = null;
        _animPeopleUntil = DateTime.Now.AddMilliseconds(900);
        RefreshAll();
    }

    private void Spaces_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || SpacesList.SelectedItem is not SpaceView sv) return;
        OpenSpace(sv.Space);
    }

    private void SpaceTile_Click(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not SpaceTileView tv) return;
        if (tv.IsAdd) AddSpace_Click(sender, e);
        else OpenSpace(tv.Space);
    }

    private void CompactDoc_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1) return;
        if (((FrameworkElement)sender).DataContext is DocView dv)
            OpenPerson(D.People.FirstOrDefault(p => p.Id == dv.Doc.PersonId));
    }

    private void StatAlerts_Click(object sender, MouseButtonEventArgs e) => Reminders_Click(sender, e);
    private void StatBackup_Click(object sender, MouseButtonEventArgs e) => Settings_Click(sender, e);

    private void Groups_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || GroupChips.SelectedItem is not GroupView gv) return;
        _groupId = gv.Group?.Id;
        _animPeopleUntil = DateTime.Now.AddMilliseconds(900);
        RefreshMiddle();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (_refreshing) return;
        if (SearchBox.Text.Trim().Length > 0) _mode = Mode.Search;
        else if (_mode == Mode.Search) _mode = _person != null ? Mode.Person : CurrentSpace != null ? Mode.Space : Mode.Home;
        RefreshAll();
    }

    internal void Reminders_Click(object sender, RoutedEventArgs e)
    {
        ClearSearch();
        _mode = Mode.Reminders;
        RefreshAll();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        CommitPending(); // password changes re-encrypt files: settle any pending delete first
        Anim.ToastHide(Toast);
        new SettingsWindow { Owner = this }.ShowDialog();
        LockBtn.Visibility = Vault.IsEncrypted ? Visibility.Visible : Visibility.Collapsed;
        if (Vault.Data != null) RefreshAll();
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        CommitPending();
        App.Restart();
    }

    private void Guide_Click(object sender, RoutedEventArgs e)
    {
        var guide = Path.Combine(AppContext.BaseDirectory, $"Mostanadati-Guide-{Loc.Code}.pdf");
        if (!File.Exists(guide)) guide = Path.Combine(AppContext.BaseDirectory, "Mostanadati-Guide-ar.pdf");
        if (File.Exists(guide)) Files.Open(guide);
        else Msg.Info(Loc.T("ملف دليل الاستخدام مش موجود جنب البرنامج. سطّب البرنامج تاني من ملف التسطيب عشان ينزل معاه."));
    }

    // =====================================================================
    // Sections
    // =====================================================================

    private void AddSpace_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SpaceDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        D.Spaces.Add(dlg.Result);
        D.People.AddRange(dlg.NewFolders);
        SaveAndRefresh();
        OpenSpace(dlg.Result);
    }

    private static Space SpaceFrom(object sender) => ((FrameworkElement)sender).DataContext switch
    {
        SpaceView v => v.Space,
        SpaceTileView t => t.Space,
        _ => null,
    };

    private void EditSpace_Click(object sender, RoutedEventArgs e)
    {
        var s = SpaceFrom(sender);
        if (s == null) return;
        if (new SpaceDialog(s) { Owner = this }.ShowDialog() == true) SaveAndRefresh();
    }

    internal void DeleteSpace_Click(object sender, RoutedEventArgs e)
    {
        var s = SpaceFrom(sender);
        if (s == null) return;
        var people = D.People.Where(p => p.SpaceId == s.Id).ToList();
        var ids = people.Select(p => p.Id).ToHashSet();
        var docs = D.Docs.Where(d => ids.Contains(d.PersonId)).ToList();
        if ((people.Count > 0 || docs.Count > 0) &&
            !Msg.Confirm(Loc.F("تمسح قسم \"{0}\"؟", s.Name) + "\n\n" + Loc.F("هيتمسح معاه {0} (شخص/فولدر) و{1} مستند.", people.Count, docs.Count) +
                         "\n" + Loc.T("(لو غيّرت رأيك هيظهر لك زرار \"تراجع\" لمدة ثواني)"))) return;
        DeleteWithUndo(Loc.F("اتمسح قسم \"{0}\"", s.Name), () =>
        {
            var files = docs.Select(d => d.StoredFile).Concat(people.Select(p => p.PhotoFile)).Where(f => !string.IsNullOrEmpty(f)).ToList();
            D.Docs.RemoveAll(d => ids.Contains(d.PersonId));
            D.People.RemoveAll(p => p.SpaceId == s.Id);
            D.Groups.RemoveAll(g => g.SpaceId == s.Id);
            D.Spaces.Remove(s);
            if (_spaceId == s.Id) { _spaceId = null; _person = null; _mode = Mode.Home; }
            return files;
        });
    }

    // =====================================================================
    // Groups
    // =====================================================================

    private void AddGroup_Click(object sender, RoutedEventArgs e)
    {
        var space = CurrentSpace;
        if (space == null) return;
        var dlg = new InputDialog(Loc.T("جروب جديد"), space.IsPeople ? Loc.T("اسم الجروب (مثلاً: عيلة حمدي)") : Loc.T("اسم التصنيف (مثلاً: عقود)"), "", withColor: true,
                                  color: InputDialog.GroupColors[D.Groups.Count % InputDialog.GroupColors.Length]) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var g = new Group { Name = dlg.Value, Color = dlg.SelectedColor, SpaceId = space.Id };
        D.Groups.Add(g);
        _groupId = g.Id;
        SaveAndRefresh();
    }

    private void RenameGroup_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GroupView { Group: { } g }) return;
        var dlg = new InputDialog(Loc.T("تعديل الجروب"), Loc.T("الاسم"), g.Name, withColor: true, color: g.Color) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        g.Name = dlg.Value;
        g.Color = dlg.SelectedColor;
        SaveAndRefresh();
    }

    private void DeleteGroup_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GroupView { Group: { } g }) return;
        DeleteWithUndo(Loc.F("اتمسح جروب \"{0}\" (اللي جواه لسه موجودين)", g.Name), () =>
        {
            D.Groups.Remove(g);
            foreach (var p in D.People) p.GroupIds.Remove(g.Id);
            if (_groupId == g.Id) _groupId = null;
            return new List<string>();
        });
    }

    // =====================================================================
    // Delete with undo
    // =====================================================================

    /// <summary>
    /// Deletes something but keeps a copy for a few seconds so the user can press "تراجع".
    /// <paramref name="apply"/> changes the data and returns the stored files to delete once undo is no longer possible.
    /// </summary>
    private void DeleteWithUndo(string message, Func<List<string>> apply)
    {
        CommitPending();
        _undoSnapshot = Vault.Snapshot();
        _undoPersonId = _person?.Id;
        _undoSpaceId = _spaceId;
        _undoMode = _mode;
        _pendingFiles.AddRange(apply());
        SaveAndRefresh(keepUndo: true);

        ToastText.Text = message;
        _toastTimer.Stop();
        _toastTimer.Start();
        Anim.ToastShow(Toast);
    }

    /// <summary>Really deletes the files of the last deletion (undo is no longer possible).</summary>
    private void CommitPending()
    {
        foreach (var f in _pendingFiles) Vault.DeleteFile(f);
        _pendingFiles.Clear();
        _undoSnapshot = null;
    }

    internal void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undoSnapshot == null) return;
        _toastTimer.Stop();
        Vault.ReplaceData(_undoSnapshot);
        _undoSnapshot = null;
        _pendingFiles.Clear();               // the files were never removed
        _spaceId = _undoSpaceId;
        _person = D.People.FirstOrDefault(p => p.Id == _undoPersonId);
        _mode = _undoMode == Mode.Person && _person == null ? Mode.Space : _undoMode;
        _lastContextKey = null;              // replay the entrance animation
        RefreshAll();
        Anim.ToastHide(Toast);
    }

    private void ToastClose_Click(object sender, RoutedEventArgs e)
    {
        _toastTimer.Stop();
        CommitPending();
        Anim.ToastHide(Toast);
    }

    // =====================================================================
    // People / folders
    // =====================================================================

    private void People_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || PeopleList.SelectedItem is not PersonView pv) return;
        _person = pv.Person;
        _mode = Mode.Person;
        ClearSearch();
        TypeFilter.SelectedItem = null;
        RefreshContent();
        RefreshReminders();
        RefreshSidebar();
    }

    private void AddPerson_Click(object sender, RoutedEventArgs e)
    {
        var space = CurrentSpace;
        if (space == null) return;
        var dlg = new PersonDialog(null, space, _groupId) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        D.People.Add(dlg.Result);
        _person = dlg.Result;
        _mode = Mode.Person;
        SaveAndRefresh();
    }

    private void EditPerson(Person p)
    {
        var space = D.Spaces.FirstOrDefault(s => s.Id == p?.SpaceId);
        if (p == null || space == null) return;
        if (new PersonDialog(p, space) { Owner = this }.ShowDialog() == true) SaveAndRefresh();
    }

    private void EditPerson_Click(object sender, RoutedEventArgs e) => EditPerson(_person);

    private void PersonItemEdit_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is PersonView pv) EditPerson(pv.Person);
    }

    private void DeletePerson_Click(object sender, RoutedEventArgs e) => DeletePerson(_person);

    internal void PersonItemDelete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is PersonView pv) DeletePerson(pv.Person);
    }

    private void DeletePerson(Person person)
    {
        if (person == null) return;
        var docs = D.Docs.Where(d => d.PersonId == person.Id).ToList();
        if (docs.Count > 0 && !Msg.Confirm(Loc.F("تمسح \"{0}\"؟", person.Name) + "\n\n" + Loc.F("هيتمسح معاه {0} مستند.", docs.Count) +
                                           "\n" + Loc.T("(لو غيّرت رأيك هيظهر لك زرار \"تراجع\" لمدة ثواني)"))) return;
        DeleteWithUndo(docs.Count > 0 ? Loc.F("اتمسح \"{0}\" و{1} مستند", person.Name, docs.Count) : Loc.F("اتمسح \"{0}\"", person.Name), () =>
        {
            var files = docs.Select(d => d.StoredFile).ToList();
            if (!string.IsNullOrEmpty(person.PhotoFile)) files.Add(person.PhotoFile);
            foreach (var d in docs) D.Docs.Remove(d);
            D.People.Remove(person);
            if (_person == person) { _person = null; _mode = Mode.Space; }
            return files;
        });
    }

    // =====================================================================
    // Documents
    // =====================================================================

    private void AddDoc_Click(object sender, RoutedEventArgs e) => AddDocument(_person?.Id, null);

    private void QuickAddDoc_Click(object sender, RoutedEventArgs e)
    {
        if (D.People.Count == 0) { Msg.Info(Loc.T("ضيف شخص أو فولدر الأول، عشان المستند يتحفظ جواه.")); return; }
        AddDocument(_person?.Id, null);
    }

    private void AddDocument(string personId, string filePath, string suggestedTitle = null)
    {
        var dlg = new DocumentDialog(null, personId, filePath, suggestedTitle) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        D.Docs.Add(dlg.Result);
        if (_mode == Mode.Person && dlg.Result.PersonId != _person?.Id)
            _person = D.People.FirstOrDefault(p => p.Id == dlg.Result.PersonId);
        SaveAndRefresh();
    }

    private void ImagesToPdf_Click(object sender, RoutedEventArgs e) => ImagesToPdf(null);

    private void QuickImages_Click(object sender, RoutedEventArgs e)
    {
        if (D.People.Count == 0) { Msg.Info(Loc.T("ضيف شخص أو فولدر الأول، عشان المستند يتحفظ جواه.")); return; }
        ImagesToPdf(null);
    }

    private void ImagesToPdf(IEnumerable<string> images)
    {
        var dlg = new ImagesPdfDialog(images) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        AddDocument(_person?.Id, dlg.PdfPath, _person != null ? Loc.F("مستند - {0}", _person.Name) : Loc.T("مستند"));
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        files = files.Where(File.Exists).ToArray();
        if (files.Length == 0) return;
        if (D.People.Count == 0) { Msg.Info(Loc.T("ضيف شخص أو فولدر الأول، عشان المستند يتحفظ جواه.")); return; }
        if (files.Length > 1 && files.All(Images.IsImage) &&
            Msg.Confirm(Loc.F("رميت {0} صور. تحب أجمعهم في ملف PDF واحد؟", files.Length) + "\n\n" + Loc.T("(لو اخترت \"لا\" هضيف كل صورة لوحدها)")))
        {
            ImagesToPdf(files);
            return;
        }
        // with a person/folder open the files go there; otherwise the dialog asks where
        foreach (var f in files) AddDocument(_mode == Mode.Person ? _person?.Id : null, f);
    }

    private static DocView DocOf(object sender) => ((FrameworkElement)sender).DataContext as DocView;

    private string Export(Doc d)
    {
        try { return Vault.ExportToTemp(d); }
        catch (Exception ex)
        {
            Msg.Error(Loc.T("مش قادر أقرا الملف ده:") + " " + ex.Message);
            return null;
        }
    }

    private void OpenDoc(Doc d)
    {
        var path = Export(d);
        if (path != null) Files.Open(path);
    }

    private void DocCard_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && DocOf(sender) is { } dv) { e.Handled = true; OpenDoc(dv.Doc); }
    }

    private void DocOpen_Click(object sender, RoutedEventArgs e)
    {
        if (DocOf(sender) is { } dv) OpenDoc(dv.Doc);
    }

    private void DocShare_Click(object sender, RoutedEventArgs e)
    {
        if (DocOf(sender) is not { } dv) return;
        var path = Export(dv.Doc);
        if (path == null) return;
        if (!ShareHelper.Share(this, path, dv.Title))
        {
            Files.CopyToClipboard(path);
            Msg.Info(Loc.T("نافذة المشاركة مش متاحة على الجهاز ده، فنسخت لك الملف.") + "\n" + Loc.T("افتح واتساب أو الإيميل واعمل لصق (Ctrl+V)."));
        }
    }

    private void DocCopy_Click(object sender, RoutedEventArgs e)
    {
        if (DocOf(sender) is not { } dv) return;
        var path = Export(dv.Doc);
        if (path == null) return;
        try
        {
            Files.CopyToClipboard(path);
            Msg.Info(Loc.T("تم نسخ الملف ✔") + "\n" + Loc.T("افتح واتساب أو تليجرام أو الإيميل واعمل لصق (Ctrl+V) في المحادثة."));
        }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أنسخ الملف:") + " " + ex.Message); }
    }

    private void DocMore_Click(object sender, RoutedEventArgs e)
    {
        var btn = (Button)sender;
        btn.ContextMenu.DataContext = btn.DataContext;
        btn.ContextMenu.PlacementTarget = btn;
        btn.ContextMenu.IsOpen = true;
    }

    private void DocSaveAs_Click(object sender, RoutedEventArgs e)
    {
        if (DocOf(sender) is not { } dv) return;
        var d = dv.Doc;
        var dlg = new SaveFileDialog
        {
            Title = Loc.T("حفظ نسخة من المستند"),
            FileName = Vault.SafeFileName(d.Title) + d.Extension,
            Filter = $"{d.Extension}|*{d.Extension}|" + Loc.T("كل الملفات") + "|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllBytes(dlg.FileName, Vault.ReadFile(d.StoredFile));
            Msg.Info(Loc.T("تم الحفظ ✔"));
        }
        catch (Exception ex) { Msg.Error(Loc.T("مش قادر أحفظ:") + " " + ex.Message); }
    }

    private void DocEdit_Click(object sender, RoutedEventArgs e)
    {
        if (DocOf(sender) is not { } dv) return;
        if (new DocumentDialog(dv.Doc, dv.Doc.PersonId) { Owner = this }.ShowDialog() == true) SaveAndRefresh();
    }

    internal void DocDelete_Click(object sender, RoutedEventArgs e)
    {
        if (DocOf(sender) is not { } dv) return;
        DeleteWithUndo(Loc.F("اتمسح \"{0}\"", dv.Title), () =>
        {
            D.Docs.Remove(dv.Doc);
            return new List<string> { dv.Doc.StoredFile };
        });
    }

    private void TypeFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_refreshing && _mode == Mode.Person) RefreshContent();
    }

    // =====================================================================
    // Auto backup
    // =====================================================================

    private async Task AutoBackupIfDue()
    {
        var s = D.Settings;
        if (!s.AutoBackup || string.IsNullOrEmpty(s.BackupFolder)) return;
        if (s.LastBackup.HasValue && (DateTime.Now - s.LastBackup.Value).TotalDays < 7) return;
        if (!Directory.Exists(Path.GetPathRoot(s.BackupFolder) ?? "")) return; // e.g. USB not plugged in
        try
        {
            var folder = s.BackupFolder;
            await Task.Run(() => Vault.CreateBackup(folder));
            s.LastBackup = DateTime.Now;
            Vault.Save();
            if (_mode == Mode.Home) RefreshHome();
        }
        catch { /* silent – will try again next time */ }
    }
}
