using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FamilyDocs;

/// <summary>
/// Developer checks (run with FAMILYDOCS_DATA pointing to an empty test folder):
///   Mostanadati.exe --selftest out.txt
///   Mostanadati.exe --shots folder [--lang en]
/// </summary>
public static class SelfTest
{
    public static void Run(string outFile)
    {
        var log = new StringBuilder();
        int fails = 0;
        void Check(string name, bool ok) { log.AppendLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; }

        try
        {
            if (Directory.Exists(Paths.Root)) Directory.Delete(Paths.Root, true);
            var work = Path.Combine(Path.GetTempPath(), "fd-selftest");
            Directory.CreateDirectory(work);

            // new vault: two sections (family + personal with a "general" folder)
            Vault.CreateNew(null);
            Check("plain vault created", Vault.Exists && !Vault.IsEncrypted);
            Check("new vault has family + personal sections", Vault.Data.Spaces.Count == 2 && Vault.Data.Spaces[0].IsPeople && !Vault.Data.Spaces[1].IsPeople);
            Check("personal section has a starting folder", Vault.Data.People.Count(p => p.SpaceId == Vault.Data.Spaces[1].Id) == 1);
            Check("each section has its own types", Vault.Data.Spaces.All(s => s.DocTypes.Count > 3) && Vault.Data.DocTypes == null);

            var src = Path.Combine(work, "passport.pdf");
            var content = Encoding.UTF8.GetBytes("%PDF-1.4 fake passport content " + Guid.NewGuid());
            File.WriteAllBytes(src, content);
            var p = new Person { Name = "مريم", SpaceId = Vault.Data.Spaces[0].Id };
            Vault.Data.People.Add(p);
            var d = new Doc { PersonId = p.Id, Title = "جواز السفر - مريم", Type = "جواز السفر", StoredFile = Vault.StoreFile(src), Extension = ".pdf", Expiry = DateTime.Today.AddDays(10) };
            Vault.Data.Docs.Add(d);
            Vault.Save();
            Check("plain file stored as-is", File.ReadAllBytes(Path.Combine(Paths.Files, d.StoredFile)).SequenceEqual(content));

            Vault.LoadPlain();
            Check("plain reload keeps doc", Vault.Data.Docs.Count == 1 && Vault.Data.People.Any(x => x.Name == "مريم"));

            // turn on password
            Vault.SetPassword("1234");
            Check("encrypted after SetPassword", Vault.IsEncrypted && File.Exists(Paths.DataEnc) && !File.Exists(Paths.DataPlain));
            d = Vault.Data.Docs[0];
            var raw = File.ReadAllBytes(Path.Combine(Paths.Files, d.StoredFile));
            Check("file on disk is encrypted", !raw.SequenceEqual(content) && !Encoding.UTF8.GetString(raw).Contains("passport"));
            Check("vault.dat has no plain names", !Encoding.UTF8.GetString(File.ReadAllBytes(Paths.DataEnc)).Contains("PDF"));
            Check("read decrypts", Vault.ReadFile(d.StoredFile).SequenceEqual(content));
            Check("wrong password rejected", !Vault.Unlock("9999"));
            Check("right password unlocks", Vault.Unlock("1234") && Vault.Data.Docs.Count == 1);
            Check("read after unlock", Vault.ReadFile(Vault.Data.Docs[0].StoredFile).SequenceEqual(content));

            Vault.SetPassword("abcd");
            Check("old password rejected after change", !Vault.CheckPassword("1234"));
            Check("new password works", Vault.Unlock("abcd") && Vault.ReadFile(Vault.Data.Docs[0].StoredFile).SequenceEqual(content));

            var tmp = Vault.ExportToTemp(Vault.Data.Docs[0]);
            Check("export to temp readable", File.ReadAllBytes(tmp).SequenceEqual(content) && tmp.EndsWith(".pdf"));

            var cache = Vault.ReadReminderCache();
            Check("reminder cache has date only", cache != null && cache.Dates.Count == 1 && !File.ReadAllText(Paths.ReminderCache).Contains("مريم"));
            Check("expiry soon detected", Expiry.Of(Vault.Data.Docs[0].Expiry, 30) == Expiry.State.Soon);

            var bdir = Path.Combine(work, "backups");
            if (Directory.Exists(bdir)) Directory.Delete(bdir, true);
            var bfile = Vault.CreateBackup(bdir);
            Check("backup created with new name", File.Exists(bfile) && Path.GetFileName(bfile).StartsWith("Mostanadati-Backup-"));
            Vault.Data.Docs.Clear();
            Vault.Save();
            Vault.RestoreBackup(bfile);
            Check("restore + unlock", Vault.Unlock("abcd") && Vault.Data.Docs.Count == 1 &&
                                      Vault.ReadFile(Vault.Data.Docs[0].StoredFile).SequenceEqual(content));

            Vault.RemovePassword();
            Check("plain after RemovePassword", !Vault.IsEncrypted && File.Exists(Paths.DataPlain) &&
                                                File.ReadAllBytes(Path.Combine(Paths.Files, Vault.Data.Docs[0].StoredFile)).SequenceEqual(content));
            Vault.LoadPlain();
            Check("plain reload after remove", Vault.Data.Docs.Count == 1);

            // ---- data saved by version 1.x (no sections, one global type list) ----
            var v1 = "{\"Version\":1,\"Groups\":[{\"Id\":\"g1\",\"Name\":\"عيلة حسن\"}],\"People\":[{\"Id\":\"p1\",\"Name\":\"حسن\",\"GroupIds\":[\"g1\"]}]," +
                     "\"Docs\":[{\"Id\":\"d1\",\"PersonId\":\"p1\",\"Title\":\"باسبور\",\"Type\":\"نوعي الخاص\"}],\"DocTypes\":[\"نوعي الخاص\",\"أخرى\"],\"Settings\":{\"ReminderDays\":60}}";
            var old = System.Text.Json.JsonSerializer.Deserialize<VaultData>(v1);
            Vault.ReplaceData(old);
            bool changed = Vault.Migrate();
            var fam = Vault.Data.Spaces.FirstOrDefault();
            Check("v1 migration: sections created", changed && Vault.Data.Spaces.Count == 2 && fam.IsPeople);
            Check("v1 migration: people + groups moved to family", Vault.Data.People.First(x => x.Id == "p1").SpaceId == fam.Id && Vault.Data.Groups[0].SpaceId == fam.Id);
            Check("v1 migration: custom types kept", fam.DocTypes.SequenceEqual(new[] { "نوعي الخاص", "أخرى" }) && Vault.Data.DocTypes == null);
            Check("v1 migration: settings + relations kept", Vault.Data.Settings.ReminderDays == 60 && Vault.Data.Relations.Count > 5 && Vault.Data.Version == 2);
            Check("v1 migration runs once", !Vault.Migrate());

            var snap = Vault.Snapshot();
            Vault.Data.Docs.Clear();
            Check("snapshot independent", snap.Docs.Count == 1 && Vault.Data.Docs.Count == 0);
            Vault.ReplaceData(snap);
            Check("replace data restores", Vault.Data.Docs.Count == 1);

            // ---- templates ----
            var (company, folders) = SpaceTemplates.Create(SpaceTemplates.ByKey("company"));
            Check("company template", !company.IsPeople && company.DocTypes.Contains(Loc.T("السجل التجاري")) && folders.Count == 1 && folders[0].SpaceId == company.Id);

            // ---- pdf ----
            var img1 = MakeImage(Path.Combine(work, "front.png"), 800, 500, Colors.SteelBlue);
            var img2 = MakeImage(Path.Combine(work, "back.jpg"), 500, 800, Colors.IndianRed);
            var pdf = PdfMaker.FromImages(new List<(string, int)> { (img1, 0), (img2, 90) });
            Check("pdf header/footer", Encoding.ASCII.GetString(pdf, 0, 8).StartsWith("%PDF-1.4") && Encoding.ASCII.GetString(pdf, pdf.Length - 6, 6).Contains("%%EOF"));
            Check("pdf has 2 pages", Encoding.ASCII.GetString(pdf).Contains("/Count 2"));

            Check("arabic normalize", Text.Normalize("أحمد") == Text.Normalize("احمد") && Text.Normalize("فاطمة") == Text.Normalize("فاطمه"));
            Check("english text exists", Strings.En.Count > 300 && Strings.En["مستنداتي"] == "My Documents");
        }
        catch (Exception ex)
        {
            fails++;
            log.AppendLine("EXCEPTION " + ex);
        }
        log.AppendLine(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");
        File.WriteAllText(outFile, log.ToString());
    }

    // ---------- screenshots of every window with sample data ----------

    public static async Task Shots(string dir)
    {
        bool en = Loc.IsEnglish;
        string N(string ar, string e) => en ? e : ar;

        Directory.CreateDirectory(dir);
        if (Directory.Exists(Paths.Root)) Directory.Delete(Paths.Root, true);
        var work = Path.Combine(Path.GetTempPath(), "fd-shots");
        Directory.CreateDirectory(work);
        var pdf = Path.Combine(work, "scan.pdf");
        File.WriteAllBytes(pdf, PdfMaker.FromImages(new List<(string, int)> { (MakeImage(Path.Combine(work, "a.png"), 600, 400, Colors.SteelBlue), 0) }));

        await Snap(new SetupWindow(), Path.Combine(dir, "01-setup.png"));
        Vault.CreateNew(null);
        await Snap(new MainWindow(), Path.Combine(dir, "02-home-empty.png"));

        var D = Vault.Data;
        var family = D.Spaces[0];
        var personal = D.Spaces[1];
        var g1 = new Group { Name = N("عيلة حسن", "Hassan's family"), Color = "#0F766E", SpaceId = family.Id };
        var g2 = new Group { Name = N("عيلة حمدي", "Hamdy's family"), Color = "#2563EB", SpaceId = family.Id };
        D.Groups.AddRange(new[] { g1, g2 });
        Person P(Space s, string n, string r, params Group[] gs)
        {
            var p = new Person { Name = n, Relation = r == null ? "" : Loc.T(r), SpaceId = s.Id, GroupIds = gs.Select(g => g.Id).ToList() };
            D.People.Add(p);
            return p;
        }
        var me = P(family, N("حسن", "Hassan"), "أنا", g1, g2);
        var wife = P(family, N("منى", "Mona"), "الزوجة", g1);
        var girl = P(family, N("مريم", "Mariam"), "بنت", g1);
        P(family, N("يوسف", "Youssef"), "ابن", g1);
        P(family, N("حمدي", "Hamdy"), "الأب", g2);
        P(family, N("سعاد", "Souad"), "الأم", g2);

        var general = D.People.First(p => p.SpaceId == personal.Id);
        var certs = P(personal, N("شهاداتي", "My certificates"), null);

        var (company, cfolders) = SpaceTemplates.Create(SpaceTemplates.ByKey("company"));
        D.Spaces.Add(company);
        D.People.AddRange(cfolders);
        var legal = P(company, N("الأوراق الرسمية", "Official papers"), null);
        var contracts = P(company, N("العقود", "Contracts"), null);

        var t = 0;
        void Add(Person p, string type, int? days, string notes = "", int addedAgo = 30)
        {
            var typ = Loc.T(type);
            D.Docs.Add(new Doc
            {
                PersonId = p.Id, Title = $"{typ} - {p.Name}", Type = typ, StoredFile = Vault.StoreFile(pdf),
                OriginalName = "scan.pdf", Extension = ".pdf", Size = new FileInfo(pdf).Length,
                Expiry = days.HasValue ? DateTime.Today.AddDays(days.Value) : null, Notes = notes,
                AddedAt = DateTime.Now.AddDays(-addedAgo).AddMinutes(t++),
            });
        }
        Add(me, "البطاقة / الهوية", 900, N("رقم: 2xxxxxxxxxxxxx", "No. 2xxxxxxxxxxxxx"), 40);
        Add(me, "جواز السفر", 20, N("الأصل في الدولاب", "Original is in the drawer"), 35);
        Add(me, "شهادة الميلاد", null, "", 33);
        Add(me, "رخصة القيادة", 400, "", 31);
        Add(girl, "جواز السفر", -12, "", 20);
        Add(wife, "البطاقة / الهوية", 1500, "", 15);
        Add(certs, "شهادة التخرج", null, "", 6);
        Add(general, "السيرة الذاتية (CV)", null, "", 4);
        Add(legal, "السجل التجاري", 45, "", 3);
        Add(legal, "البطاقة الضريبية", 25, "", 2);
        Add(contracts, "عقد إيجار", 200, "", 1);
        Vault.Save();

        await Snap(new MainWindow(), Path.Combine(dir, "03-home.png"));
        await Snap(new MainWindow(), Path.Combine(dir, "04-family.png"), w => ((MainWindow)w).OpenSpace(family));
        await Snap(new MainWindow(), Path.Combine(dir, "05-person.png"), w => { var m = (MainWindow)w; m.OpenSpace(family); m.PeopleList.SelectedIndex = 0; });
        await Snap(new MainWindow(), Path.Combine(dir, "06-group.png"), w => { var m = (MainWindow)w; m.OpenSpace(family); m.GroupChips.SelectedIndex = 2; });
        await Snap(new MainWindow(), Path.Combine(dir, "07-company.png"), w => { var m = (MainWindow)w; m.OpenSpace(company); m.PeopleList.SelectedIndex = 1; });
        await Snap(new MainWindow(), Path.Combine(dir, "08-search.png"), w => ((MainWindow)w).SearchBox.Text = N("جواز", "passport"));
        await Snap(new MainWindow(), Path.Combine(dir, "09-reminders.png"), w => ((MainWindow)w).Reminders_Click(null, null));
        await Snap(new SpaceDialog(), Path.Combine(dir, "10-new-section.png"));
        await Snap(new PersonDialog(null, family, g1.Id), Path.Combine(dir, "11-person-dialog.png"));
        await Snap(new PersonDialog(null, company), Path.Combine(dir, "12-folder-dialog.png"));
        await Snap(new DocumentDialog(D.Docs[1], me.Id), Path.Combine(dir, "13-doc-dialog.png"));
        await Snap(new ImagesPdfDialog(new[] { Path.Combine(work, "a.png") }), Path.Combine(dir, "14-images.png"));
        await Snap(new ListEditorWindow(Loc.F("أنواع المستندات — {0}", family.Name), Loc.T("الأنواع اللي بتظهر لما تضيف مستند. لو غيّرت اسم نوع، كل المستندات اللي من النوع ده هتتغير معاه. ولو مسحت نوع، المستندات بتفضل زي ما هي."),
                                            family.DocTypes, family.DocTypes.ToArray()), Path.Combine(dir, "15-list-editor.png"));
        await Snap(new SettingsWindow(), Path.Combine(dir, "16-settings.png"));
        await Snap(new LoginWindow(), Path.Combine(dir, "17-login.png"));
        var pop = new ReminderPopup();
        pop.Message.Text = Loc.F("عندك {0}. افتح البرنامج عشان تشوفهم وتجددهم.", Loc.F("{0} مستندات هتنتهي خلال {1} يوم", 3, 30) + Loc.T(" و") + Loc.T("مستند منتهي"));
        await Snap(pop, Path.Combine(dir, "18-popup.png"));

        // delete -> toast -> undo, checked for real
        var log = new StringBuilder();
        string storedFile = null;
        int before = D.Docs.Count;
        await Snap(new MainWindow(), Path.Combine(dir, "19-undo-toast.png"), w =>
        {
            var mw = (MainWindow)w;
            mw.OpenSpace(family);
            mw.PeopleList.SelectedIndex = 0;
            mw.UpdateLayout();
            var item = mw.DocsList.Items[1];
            storedFile = ((DocView)item).Doc.StoredFile;
            mw.DocDelete_Click(new System.Windows.FrameworkElement { DataContext = item }, null);
            log.AppendLine($"after delete: docs {Vault.Data.Docs.Count} (was {before}), file kept: {File.Exists(Path.Combine(Paths.Files, storedFile))}, toast: {mw.Toast.Visibility}");
        }, keepOpen: w =>
        {
            var mw = (MainWindow)w;
            mw.Undo_Click(null, null);
            log.AppendLine($"after undo: docs {Vault.Data.Docs.Count}, readable: {Vault.ReadFile(storedFile).Length > 0}");
            mw.DocDelete_Click(new System.Windows.FrameworkElement { DataContext = mw.DocsList.Items.Cast<DocView>().First(v => v.Doc.StoredFile == storedFile) }, null);
        });
        log.AppendLine($"after close: docs {Vault.Data.Docs.Count}, file deleted: {!File.Exists(Path.Combine(Paths.Files, storedFile))}");

        // delete a whole section and undo it
        await Snap(new MainWindow(), Path.Combine(work, "tmp.png"), w =>
        {
            var mw = (MainWindow)w;
            int spaces = Vault.Data.Spaces.Count, docs = Vault.Data.Docs.Count;
            var tile = new SpaceView { Space = Vault.Data.Spaces.First(s => s.Id == company.Id) };
            Msg.AutoAnswer = true;
            mw.DeleteSpace_Click(new System.Windows.FrameworkElement { DataContext = tile }, null);
            log.AppendLine($"section delete: spaces {Vault.Data.Spaces.Count} (was {spaces}), docs {Vault.Data.Docs.Count} (was {docs})");
            mw.Undo_Click(null, null);
            log.AppendLine($"section undo: spaces {Vault.Data.Spaces.Count}, docs {Vault.Data.Docs.Count}");
            Msg.AutoAnswer = null;
        });
        File.WriteAllText(Path.Combine(work, "undo-test.txt"), log.ToString());
        File.Copy(Path.Combine(work, "undo-test.txt"), Path.Combine(Path.GetDirectoryName(dir.TrimEnd('\\')) ?? dir, $"undo-test-{Loc.Code}.txt"), true);
    }

    private static async Task Snap(System.Windows.Window w, string file, Action<System.Windows.Window> setup = null, Action<System.Windows.Window> keepOpen = null)
    {
        w.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
        w.Left = -6000; w.Top = 0;
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        w.Show();
        await Task.Delay(300);
        setup?.Invoke(w);
        await Task.Delay(700);
        var root = (System.Windows.FrameworkElement)VisualTreeHelper.GetChild(w, 0);
        int W = (int)root.ActualWidth, H = (int)root.ActualHeight;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(w.Background is SolidColorBrush { Color.A: > 0 } bg ? bg : Brushes.White, null, new System.Windows.Rect(0, 0, W, H));
            dc.DrawRectangle(new VisualBrush(root), null, new System.Windows.Rect(0, 0, W, H));
        }
        var rtb = new RenderTargetBitmap(W * 2, H * 2, 192, 192, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(file)) enc.Save(fs);
        keepOpen?.Invoke(w);
        w.Close();
    }

    private static string MakeImage(string path, int w, int h, Color c)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(c), null, new System.Windows.Rect(0, 0, w, h));
            dc.DrawRectangle(Brushes.White, null, new System.Windows.Rect(20, 20, w / 3.0, h / 4.0));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        BitmapEncoder enc = path.EndsWith(".png") ? new PngBitmapEncoder() : new JpegBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
        return path;
    }
}
