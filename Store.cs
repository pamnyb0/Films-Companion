using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Data.Sqlite;

namespace FilmsCompanion;

public sealed class CompanionSettings
{
    public bool RecommendationsEnabled { get; set; }
    public bool LocalisationEnabled { get; set; }
    public Dictionary<Guid, string> Profiles { get; set; } = new();
    public string[] TranslationLanguages { get; set; } = ["es", "de"];
    public static bool IsLanguage(string? language) => language is "en" or "es" or "de" or "sv";
}

public sealed record Recommendation(Guid Id, Guid SenderId, Guid RecipientId, Guid ItemId, string Message, string CreatedAt, string? ReadAt);

public sealed class CompanionStore
{
    private readonly string _connectionString;
    public CompanionSettings Settings { get; }
    public CompanionStore(IApplicationPaths paths) : this(Path.Combine(paths.DataPath, "films-companion")) { }
    public CompanionStore(string directory)
    {
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var configPath = Path.Combine(directory, "settings.json");
        Settings = File.Exists(configPath)
            ? JsonSerializer.Deserialize<CompanionSettings>(File.ReadAllText(configPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new()
            : new();
        var db = Path.Combine(directory, "companion.db");
        _connectionString = new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadWriteCreate, DefaultTimeout = 5, Pooling = false }.ToString();
        using var c = Open();
        using var cmd = c.CreateCommand();
        // Separat databas: inga direkta skrivningar till Jellyfins databas.
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS profile_languages(user_id TEXT PRIMARY KEY, language TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS translations(item_id TEXT NOT NULL, language TEXT NOT NULL, overview TEXT NOT NULL, fetched_at TEXT NOT NULL, provider_id TEXT NOT NULL, PRIMARY KEY(item_id,language));
            CREATE TABLE IF NOT EXISTS recommendations(id TEXT PRIMARY KEY, sender_id TEXT NOT NULL, recipient_id TEXT NOT NULL, item_id TEXT NOT NULL, message TEXT NOT NULL, created_at TEXT NOT NULL, read_at TEXT);
            CREATE INDEX IF NOT EXISTS ix_recipient_created ON recommendations(recipient_id,created_at);
            CREATE INDEX IF NOT EXISTS ix_sender_created ON recommendations(sender_id,created_at);
            """;
        cmd.ExecuteNonQuery();
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(db, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
    private SqliteConnection Open() { var c = new SqliteConnection(_connectionString); c.Open(); return c; }
    private static string Key(Guid id) => id.ToString("D");
    private static string Now() => DateTimeOffset.UtcNow.ToString("O");
    public bool Allowed(Guid userId) => userId != Guid.Empty && Settings.Profiles.ContainsKey(userId);
    public string Language(Guid userId)
    {
        if (!Allowed(userId)) return "en";
        using var c=Open(); using var cmd=c.CreateCommand();
        cmd.CommandText="SELECT language FROM profile_languages WHERE user_id=$id";
        cmd.Parameters.AddWithValue("$id",Key(userId));
        var stored=cmd.ExecuteScalar() as string;
        if (CompanionSettings.IsLanguage(stored)) return stored!;
        return CompanionSettings.IsLanguage(Settings.Profiles[userId]) ? Settings.Profiles[userId] : "en";
    }
    public void SaveLanguage(Guid userId,string language)
    {
        if (!Allowed(userId) || !CompanionSettings.IsLanguage(language)) throw new ArgumentException("Invalid language/profile");
        using var c=Open();using var cmd=c.CreateCommand();
        cmd.CommandText="INSERT INTO profile_languages(user_id,language) VALUES($id,$lang) ON CONFLICT(user_id) DO UPDATE SET language=excluded.language";
        cmd.Parameters.AddWithValue("$id",Key(userId));cmd.Parameters.AddWithValue("$lang",language);cmd.ExecuteNonQuery();
    }
    public IReadOnlyDictionary<Guid,string> GetTranslations(IEnumerable<Guid> ids,string language)
    {
        var result=new Dictionary<Guid,string>();
        using var c=Open();using var cmd=c.CreateCommand();
        cmd.CommandText="SELECT overview FROM translations WHERE item_id=$id AND language=$lang";
        var id=cmd.Parameters.Add("$id",SqliteType.Text);cmd.Parameters.AddWithValue("$lang",language);
        foreach (var value in ids.Distinct())
        {
            id.Value=Key(value);var text=cmd.ExecuteScalar() as string;
            if (!string.IsNullOrWhiteSpace(text)) result[value]=text;
        }
        return result;
    }
    public bool TranslationFresh(Guid item,string language,string providerId)
    {
        using var c=Open();using var cmd=c.CreateCommand();
        cmd.CommandText="SELECT fetched_at FROM translations WHERE item_id=$id AND language=$lang AND provider_id=$provider";
        cmd.Parameters.AddWithValue("$id",Key(item));cmd.Parameters.AddWithValue("$lang",language);cmd.Parameters.AddWithValue("$provider",providerId);
        return DateTimeOffset.TryParse(cmd.ExecuteScalar() as string,out var fetched) && fetched>DateTimeOffset.UtcNow.AddDays(-30);
    }
    public void SaveTranslation(Guid item,string language,string overview,string providerId)
    {
        using var c=Open();using var cmd=c.CreateCommand();
        cmd.CommandText="INSERT INTO translations(item_id,language,overview,fetched_at,provider_id) VALUES($id,$lang,$text,$at,$provider) ON CONFLICT(item_id,language) DO UPDATE SET overview=excluded.overview,fetched_at=excluded.fetched_at,provider_id=excluded.provider_id";
        cmd.Parameters.AddWithValue("$id",Key(item));cmd.Parameters.AddWithValue("$lang",language);cmd.Parameters.AddWithValue("$text",overview);cmd.Parameters.AddWithValue("$at",Now());cmd.Parameters.AddWithValue("$provider",providerId);cmd.ExecuteNonQuery();
    }
    public Recommendation Add(Guid sender,Guid recipient,Guid item,string message)
    {
        if (!Allowed(sender)||!Allowed(recipient)||sender==recipient||item==Guid.Empty||message.Length>2000) throw new ArgumentException("Invalid recommendation");
        var r=new Recommendation(Guid.NewGuid(),sender,recipient,item,message,Now(),null);
        using var c=Open();using var tx=c.BeginTransaction();using var cmd=c.CreateCommand();cmd.Transaction=tx;
        // Begränsa utskick per avsändare och dygn. Ingen automatisk utsändning.
        cmd.CommandText="SELECT COUNT(*) FROM recommendations WHERE sender_id=$s AND created_at >= $since";
        cmd.Parameters.AddWithValue("$s",Key(sender));cmd.Parameters.AddWithValue("$since",DateTimeOffset.UtcNow.AddDays(-1).ToString("O"));
        if(Convert.ToInt32(cmd.ExecuteScalar())>=30) throw new InvalidOperationException("Daily limit reached");
        cmd.Parameters.Clear();
        cmd.CommandText="INSERT INTO recommendations VALUES($id,$s,$r,$i,$m,$at,NULL)";
        cmd.Parameters.AddWithValue("$id",Key(r.Id));cmd.Parameters.AddWithValue("$s",Key(sender));cmd.Parameters.AddWithValue("$r",Key(recipient));cmd.Parameters.AddWithValue("$i",Key(item));cmd.Parameters.AddWithValue("$m",message);cmd.Parameters.AddWithValue("$at",r.CreatedAt);cmd.ExecuteNonQuery();tx.Commit();
        return r;
    }
    public List<Recommendation> List(Guid actor,bool sent)
    {
        if(!Allowed(actor)) return [];
        using var c=Open();using var cmd=c.CreateCommand();
        cmd.CommandText=sent
            ? "SELECT id,sender_id,recipient_id,item_id,message,created_at,read_at FROM recommendations WHERE sender_id=$user ORDER BY created_at DESC LIMIT 100"
            : "SELECT id,sender_id,recipient_id,item_id,message,created_at,read_at FROM recommendations WHERE recipient_id=$user ORDER BY created_at DESC LIMIT 100";
        cmd.Parameters.AddWithValue("$user",Key(actor));using var reader=cmd.ExecuteReader();var result=new List<Recommendation>();
        while(reader.Read()) result.Add(new(Guid.Parse(reader.GetString(0)),Guid.Parse(reader.GetString(1)),Guid.Parse(reader.GetString(2)),Guid.Parse(reader.GetString(3)),reader.GetString(4),reader.GetString(5),reader.IsDBNull(6)?null:reader.GetString(6)));
        return result;
    }
    public bool MarkRead(Guid actor,Guid id)
    {
        if(!Allowed(actor))return false;
        using var c=Open();using var cmd=c.CreateCommand();
        cmd.CommandText="UPDATE recommendations SET read_at=COALESCE(read_at,$at) WHERE id=$id AND recipient_id=$user";
        cmd.Parameters.AddWithValue("$id",Key(id));cmd.Parameters.AddWithValue("$user",Key(actor));cmd.Parameters.AddWithValue("$at",Now());return cmd.ExecuteNonQuery()>0;
    }
}