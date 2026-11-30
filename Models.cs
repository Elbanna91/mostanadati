namespace FamilyDocs;

/// <summary>A section of the app: "العيلة" (people), "شخصي", "الدراسة", "الشركة" (folders) ...</summary>
public class Space
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Color { get; set; } = "#0F766E";
    /// <summary>"people" = items are persons (name, relation, photo). "folders" = items are folders.</summary>
    public string Kind { get; set; } = "folders";
    public List<string> DocTypes { get; set; } = new();

    public bool IsPeople => Kind == "people";
}

public class Group
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SpaceId { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#0F766E";
}

/// <summary>A person (in a people section) or a folder (in a folders section).</summary>
public class Person
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SpaceId { get; set; }
    public string Name { get; set; } = "";
    public string Relation { get; set; } = "";
    public string PhotoFile { get; set; }
    public List<string> GroupIds { get; set; } = new();
    public string Notes { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class Doc
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string PersonId { get; set; }
    public string Title { get; set; } = "";
    public string Type { get; set; } = "";
    public string StoredFile { get; set; }
    public string OriginalName { get; set; } = "";
    public string Extension { get; set; } = "";
    public long Size { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.Now;
    public DateTime? Expiry { get; set; }
    public string Notes { get; set; } = "";
}

public class AppSettings
{
    public int ReminderDays { get; set; } = 30;
    public string BackupFolder { get; set; }
    public bool AutoBackup { get; set; } = true;
    public DateTime? LastBackup { get; set; }
}

public class VaultData
{
    public int Version { get; set; } = 2;
    public List<Space> Spaces { get; set; } = new();
    public List<Group> Groups { get; set; } = new();
    public List<Person> People { get; set; } = new();
    public List<Doc> Docs { get; set; } = new();
    /// <summary>Version 1 kept one global list; now each section has its own. Kept only to migrate old data.</summary>
    public List<string> DocTypes { get; set; }
    public List<string> Relations { get; set; } = SpaceTemplates.DefaultRelations.Select(Loc.T).ToList();
    public AppSettings Settings { get; set; } = new();
}

public class AuthInfo
{
    public bool Encrypted { get; set; }
    public string Salt { get; set; }
    public int Iterations { get; set; }
    public string WrappedKey { get; set; }
}

public class ReminderCache
{
    public int Days { get; set; } = 30;
    public List<DateTime> Dates { get; set; } = new();
}

/// <summary>Ready-made sections the user can add with one click.</summary>
public static class SpaceTemplates
{
    public record Template(string Key, string Name, string Icon, string Color, string Kind, string Description, string[] Types, string[] Folders);

    public static readonly string[] DefaultRelations =
        { "أنا", "الزوجة", "الزوج", "ابن", "بنت", "الأب", "الأم", "أخ", "أخت", "جد", "جدة", "قريب", "قريبة" };

    public static readonly string[] FamilyTypes =
    {
        "البطاقة / الهوية", "جواز السفر", "شهادة الميلاد", "قسيمة / عقد الزواج", "رخصة القيادة", "رخصة العربية",
        "الإقامة / الفيزا", "شهادة دراسية", "تقرير طبي", "عقد", "أخرى",
    };

    public static readonly Template[] All =
    {
        new("family", "العيلة", "", "#0F766E", "people",
            "أفراد العيلة، ولكل شخص ورقه (بطاقة، باسبور، شهادة ميلاد...)", FamilyTypes, Array.Empty<string>()),
        new("personal", "شخصي", "", "#2563EB", "folders",
            "ورقك الشخصي: شهادات، CV، عقود، فواتير وضمانات",
            new[] { "البطاقة / الهوية", "جواز السفر", "رخصة القيادة", "شهادة التخرج", "السيرة الذاتية (CV)", "شهادة خبرة",
                    "عقد", "فاتورة / ضمان", "تأمين", "تقرير طبي", "أخرى" },
            new[] { "عام" }),
        new("study", "الدراسة", "", "#7C3AED", "folders",
            "شهادات، كشوف درجات، كورسات، أبحاث",
            new[] { "شهادة", "كشف درجات", "شهادة كورس", "بحث / مشروع", "خطاب توصية", "إثبات قيد", "أخرى" },
            new[] { "عام" }),
        new("company", "الشركة", "", "#EA580C", "folders",
            "سجل تجاري، بطاقة ضريبية، عقود، فواتير",
            new[] { "السجل التجاري", "البطاقة الضريبية", "رخصة مزاولة النشاط", "عقد تأسيس", "عقد إيجار", "عقد عميل",
                    "فاتورة", "إقرار ضريبي", "تأمينات", "توكيل", "أخرى" },
            new[] { "عام" }),
        new("empty", "قسم جديد", "", "#475569", "folders",
            "قسم فاضي ترتّبه زي ما إنت عايز", new[] { "أخرى" }, new[] { "عام" }),
    };

    public static readonly string[] Icons =
        { "", "", "", "", "", "", "", "", "", "", "", "" };

    /// <summary>Creates the section (texts in the current language) and its starting folders.</summary>
    public static (Space space, List<Person> folders) Create(Template t, string name = null)
    {
        var s = new Space
        {
            Name = string.IsNullOrWhiteSpace(name) ? Loc.T(t.Name) : name.Trim(),
            Icon = t.Icon,
            Color = t.Color,
            Kind = t.Kind,
            DocTypes = t.Types.Select(Loc.T).ToList(),
        };
        var folders = t.Folders.Select(f => new Person { Name = Loc.T(f), SpaceId = s.Id }).ToList();
        return (s, folders);
    }

    public static Template ByKey(string key) => All.First(t => t.Key == key);
}
