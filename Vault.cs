using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FamilyDocs;

public static class Paths
{
    public static readonly string Root =
        Environment.GetEnvironmentVariable("FAMILYDOCS_DATA") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FamilyDocs");

    public static string Files => Path.Combine(Root, "files");
    public static string Auth => Path.Combine(Root, "auth.json");
    public static string DataPlain => Path.Combine(Root, "vault.json");
    public static string DataEnc => Path.Combine(Root, "vault.dat");
    public static string ReminderCache => Path.Combine(Root, "reminders.json");
    public static string Temp => Path.Combine(Path.GetTempPath(), "FamilyDocs");
}

/// <summary>Stores all data and files. When a password is set, everything is encrypted with AES-256-GCM.</summary>
public static class Vault
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("FDV1");
    private const int Iterations = 300_000;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static VaultData Data { get; private set; }
    private static byte[] _key; // null = no password

    public static bool IsEncrypted => _key != null;
    public static bool Exists => File.Exists(Paths.Auth);

    public static AuthInfo ReadAuth() =>
        JsonSerializer.Deserialize<AuthInfo>(File.ReadAllText(Paths.Auth));

    // ---------- create / open ----------

    public static void CreateNew(string password)
    {
        Directory.CreateDirectory(Paths.Files);
        Data = new VaultData();
        Migrate();
        if (string.IsNullOrEmpty(password))
        {
            _key = null;
            WriteAuth(new AuthInfo { Encrypted = false });
        }
        else
        {
            _key = RandomNumberGenerator.GetBytes(32);
            WriteAuth(WrapKey(_key, password));
        }
        Save();
    }

    public static bool Unlock(string password)
    {
        var auth = ReadAuth();
        if (!auth.Encrypted) { LoadPlain(); return true; }
        try
        {
            var salt = Convert.FromBase64String(auth.Salt);
            var kek = Rfc2898DeriveBytes.Pbkdf2(password ?? "", salt, auth.Iterations, HashAlgorithmName.SHA256, 32);
            _key = Decrypt(kek, Convert.FromBase64String(auth.WrappedKey));
        }
        catch (CryptographicException)
        {
            _key = null;
            return false;
        }
        Data = JsonSerializer.Deserialize<VaultData>(Decrypt(_key, File.ReadAllBytes(Paths.DataEnc)));
        Directory.CreateDirectory(Paths.Files);
        if (Migrate()) Save();
        return true;
    }

    public static void LoadPlain()
    {
        _key = null;
        Data = File.Exists(Paths.DataPlain)
            ? JsonSerializer.Deserialize<VaultData>(File.ReadAllText(Paths.DataPlain))
            : new VaultData();
        Directory.CreateDirectory(Paths.Files);
        if (Migrate()) Save();
    }

    /// <summary>
    /// Brings data from older versions up to date. Version 1 had no sections: everything goes into an
    /// "العيلة" section (keeping the user's document types), and a "شخصي" section is added.
    /// Returns true when something changed.
    /// </summary>
    public static bool Migrate()
    {
        bool changed = false;
        if (Data.Spaces.Count == 0)
        {
            var (family, _) = SpaceTemplates.Create(SpaceTemplates.ByKey("family"));
            if (Data.DocTypes is { Count: > 0 }) family.DocTypes = Data.DocTypes.ToList();
            Data.Spaces.Add(family);
            var (personal, folders) = SpaceTemplates.Create(SpaceTemplates.ByKey("personal"));
            Data.Spaces.Add(personal);
            Data.People.AddRange(folders);
            changed = true;
        }
        var first = Data.Spaces[0].Id;
        var ids = Data.Spaces.Select(s => s.Id).ToHashSet();
        foreach (var p in Data.People.Where(p => p.SpaceId == null || !ids.Contains(p.SpaceId))) { p.SpaceId = first; changed = true; }
        foreach (var g in Data.Groups.Where(g => g.SpaceId == null || !ids.Contains(g.SpaceId))) { g.SpaceId = first; changed = true; }
        if (Data.DocTypes != null) { Data.DocTypes = null; changed = true; }
        Data.Relations ??= SpaceTemplates.DefaultRelations.Select(Loc.T).ToList();
        if (Data.Version < 2) { Data.Version = 2; changed = true; }
        return changed;
    }

    public static void Save()
    {
        Directory.CreateDirectory(Paths.Root);
        var json = JsonSerializer.SerializeToUtf8Bytes(Data, JsonOpts);
        if (IsEncrypted)
        {
            WriteAtomic(Paths.DataEnc, Encrypt(_key, json));
            TryDelete(Paths.DataPlain);
        }
        else
        {
            WriteAtomic(Paths.DataPlain, json);
            TryDelete(Paths.DataEnc);
        }
        WriteReminderCache();
    }

    /// <summary>Deep copy of the current data (used for undo).</summary>
    public static VaultData Snapshot() =>
        JsonSerializer.Deserialize<VaultData>(JsonSerializer.SerializeToUtf8Bytes(Data));

    public static void ReplaceData(VaultData data)
    {
        Data = data;
        Save();
    }

    // ---------- files ----------

    public static string StoreFile(string sourcePath) => StoreBytes(File.ReadAllBytes(sourcePath));

    public static string StoreBytes(byte[] bytes)
    {
        Directory.CreateDirectory(Paths.Files);
        var name = Guid.NewGuid().ToString("N");
        WriteAtomic(Path.Combine(Paths.Files, name), IsEncrypted ? Encrypt(_key, bytes) : bytes);
        return name;
    }

    public static byte[] ReadFile(string stored)
    {
        var raw = File.ReadAllBytes(Path.Combine(Paths.Files, stored));
        if (_key != null && HasMagic(raw)) return Decrypt(_key, raw);
        return raw;
    }

    public static void DeleteFile(string stored)
    {
        if (!string.IsNullOrEmpty(stored)) TryDelete(Path.Combine(Paths.Files, stored));
    }

    /// <summary>Writes a readable copy of the document to a temp folder (removed when the app closes).</summary>
    public static string ExportToTemp(Doc d)
    {
        var dir = Path.Combine(Paths.Temp, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, SafeFileName(d.Title) + d.Extension);
        File.WriteAllBytes(path, ReadFile(d.StoredFile));
        return path;
    }

    public static string SafeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = Loc.T("مستند");
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
        return name.Trim().TrimEnd('.');
    }

    public static void CleanTemp()
    {
        try { if (Directory.Exists(Paths.Temp)) Directory.Delete(Paths.Temp, true); } catch { }
    }

    // ---------- password management ----------

    /// <summary>Sets a new password (turns on encryption if it was off).</summary>
    public static void SetPassword(string newPassword)
    {
        if (IsEncrypted)
        {
            WriteAuth(WrapKey(_key, newPassword)); // same key, re-wrapped – files stay as they are
            return;
        }
        var newKey = RandomNumberGenerator.GetBytes(32);
        ConvertAllFiles(bytes => Encrypt(newKey, bytes));
        _key = newKey;
        Save();
        WriteAuth(WrapKey(_key, newPassword));
    }

    public static bool CheckPassword(string password)
    {
        var auth = ReadAuth();
        if (!auth.Encrypted) return true;
        try
        {
            var kek = Rfc2898DeriveBytes.Pbkdf2(password ?? "", Convert.FromBase64String(auth.Salt), auth.Iterations, HashAlgorithmName.SHA256, 32);
            Decrypt(kek, Convert.FromBase64String(auth.WrappedKey));
            return true;
        }
        catch (CryptographicException) { return false; }
    }

    public static void RemovePassword()
    {
        if (!IsEncrypted) return;
        var oldKey = _key;
        ConvertAllFiles(bytes => HasMagic(bytes) ? Decrypt(oldKey, bytes) : bytes);
        _key = null;
        Save();
        WriteAuth(new AuthInfo { Encrypted = false });
    }

    private static void ConvertAllFiles(Func<byte[], byte[]> transform)
    {
        var stored = Data.Docs.Select(d => d.StoredFile)
            .Concat(Data.People.Select(p => p.PhotoFile))
            .Where(s => !string.IsNullOrEmpty(s) && File.Exists(Path.Combine(Paths.Files, s)))
            .Distinct().ToList();
        foreach (var s in stored)
        {
            var plain = ReadFile(s);
            WriteAtomic(Path.Combine(Paths.Files, s), transform(plain));
        }
    }

    // ---------- backup ----------

    public static string CreateBackup(string folder)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"Mostanadati-Backup-{DateTime.Now:yyyy-MM-dd_HH-mm}.fdbak");
        var tmp = file + ".tmp";
        TryDelete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var f in new[] { Paths.Auth, Paths.DataPlain, Paths.DataEnc })
                if (File.Exists(f)) zip.CreateEntryFromFile(f, Path.GetFileName(f));
            if (Directory.Exists(Paths.Files))
                foreach (var f in Directory.GetFiles(Paths.Files))
                    zip.CreateEntryFromFile(f, "files/" + Path.GetFileName(f), CompressionLevel.Fastest);
        }
        File.Move(tmp, file, true);

        // keep only the newest 5 backups
        foreach (var old in new DirectoryInfo(folder).GetFiles("*-Backup-*.fdbak")
                     .OrderByDescending(f => f.CreationTimeUtc).Skip(5))
            TryDelete(old.FullName);
        return file;
    }

    /// <summary>Replaces all current data with the content of a backup file. The app must restart afterwards.</summary>
    public static void RestoreBackup(string backupFile)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "FamilyDocsRestore-" + Guid.NewGuid().ToString("N")[..8]);
        ZipFile.ExtractToDirectory(backupFile, tmp);
        try
        {
            if (!File.Exists(Path.Combine(tmp, "auth.json")))
                throw new InvalidDataException(Loc.T("الملف ده مش نسخة احتياطية صحيحة من البرنامج."));

            Directory.CreateDirectory(Paths.Root);
            foreach (var f in new[] { Paths.Auth, Paths.DataPlain, Paths.DataEnc, Paths.ReminderCache }) TryDelete(f);
            if (Directory.Exists(Paths.Files)) Directory.Delete(Paths.Files, true);

            foreach (var f in Directory.GetFiles(tmp))
                File.Copy(f, Path.Combine(Paths.Root, Path.GetFileName(f)), true);
            Directory.CreateDirectory(Paths.Files);
            var tmpFiles = Path.Combine(tmp, "files");
            if (Directory.Exists(tmpFiles))
                foreach (var f in Directory.GetFiles(tmpFiles))
                    File.Copy(f, Path.Combine(Paths.Files, Path.GetFileName(f)), true);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
        Data = null;
        _key = null;
    }

    // ---------- reminders cache (no names – only dates, so it is safe to keep unencrypted) ----------

    private static void WriteReminderCache()
    {
        try
        {
            var cache = new ReminderCache
            {
                Days = Data.Settings.ReminderDays,
                Dates = Data.Docs.Where(d => d.Expiry.HasValue).Select(d => d.Expiry.Value.Date).ToList(),
            };
            File.WriteAllText(Paths.ReminderCache, JsonSerializer.Serialize(cache));
        }
        catch { }
    }

    public static ReminderCache ReadReminderCache()
    {
        try { return JsonSerializer.Deserialize<ReminderCache>(File.ReadAllText(Paths.ReminderCache)); }
        catch { return null; }
    }

    // ---------- crypto helpers ----------

    private static AuthInfo WrapKey(byte[] key, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var kek = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return new AuthInfo
        {
            Encrypted = true,
            Salt = Convert.ToBase64String(salt),
            Iterations = Iterations,
            WrappedKey = Convert.ToBase64String(Encrypt(kek, key)),
        };
    }

    private static byte[] Encrypt(byte[] key, byte[] plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        var output = new byte[4 + 12 + 16 + cipher.Length];
        Magic.CopyTo(output, 0);
        nonce.CopyTo(output, 4);
        tag.CopyTo(output, 16);
        cipher.CopyTo(output, 32);
        return output;
    }

    private static byte[] Decrypt(byte[] key, byte[] data)
    {
        if (!HasMagic(data) || data.Length < 32) throw new CryptographicException("bad data");
        var plain = new byte[data.Length - 32];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(data.AsSpan(4, 12), data.AsSpan(32), data.AsSpan(16, 16), plain);
        return plain;
    }

    private static bool HasMagic(byte[] d) =>
        d.Length >= 4 && d[0] == Magic[0] && d[1] == Magic[1] && d[2] == Magic[2] && d[3] == Magic[3];

    private static void WriteAuth(AuthInfo auth) =>
        WriteAtomic(Paths.Auth, JsonSerializer.SerializeToUtf8Bytes(auth, JsonOpts));

    private static void WriteAtomic(string path, byte[] bytes)
    {
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, true);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
