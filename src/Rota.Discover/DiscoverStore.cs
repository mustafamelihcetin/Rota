using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rota.Discover;

/// <summary>
/// The job finder's own file next to Rota's data (discover.json): workplaces, found jobs, settings.
/// Atomic writes, 14 daily backups. Kept apart from Rota's application list so neither can damage the other.
/// </summary>
public sealed class DiscoverStore(string folder)
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private static readonly object Gate = new();

    public string Folder { get; } = folder;
    public string DataPath => Path.Combine(Folder, "discover.json");
    private string BackupDir => Path.Combine(Folder, "backups");

    public AvData Load()
    {
        if (!File.Exists(DataPath)) return new AvData();
        try { return JsonSerializer.Deserialize<AvData>(File.ReadAllText(DataPath), Json) ?? new AvData(); }
        catch (JsonException)
        {
            File.Copy(DataPath, DataPath + ".broken", overwrite: true);
            var last = Directory.Exists(BackupDir) ? Directory.GetFiles(BackupDir, "discover-*.json").Order().LastOrDefault() : null;
            return last is null ? new AvData() : JsonSerializer.Deserialize<AvData>(File.ReadAllText(last), Json) ?? new AvData();
        }
    }

    public void Save(AvData data)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Folder);
            var tmp = DataPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
            File.Move(tmp, DataPath, overwrite: true);
            Directory.CreateDirectory(BackupDir);
            var today = Path.Combine(BackupDir, $"discover-{DateTime.Now:yyyy-MM-dd}.json");
            if (!File.Exists(today)) File.Copy(DataPath, today);
            foreach (var old in Directory.GetFiles(BackupDir, "discover-*.json").Order().SkipLast(14)) File.Delete(old);
        }
    }

    /// <summary>
    /// One-time move from the earlier stand-alone finder (its data.json): everything the user found and marked comes along.
    /// The old file is left in place. Returns true when something was imported.
    /// </summary>
    public bool ImportLegacy(string legacyDataJson)
    {
        if (File.Exists(DataPath) || !File.Exists(legacyDataJson)) return false;
        var json = File.ReadAllText(legacyDataJson).Replace("\"TsoNextId\"", "\"DirectoryNextId\"").Replace("\"TsoMaxId\"", "\"DirectoryMaxId\"");
        var data = JsonSerializer.Deserialize<AvData>(json, Json);
        if (data is null) return false;
        data.Settings.SetupDone = true;
        Save(data);
        return true;
    }
}
